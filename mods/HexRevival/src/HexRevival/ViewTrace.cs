using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// Dev "viewtrace &lt;card name&gt; | off": logs every move of that card's view in a battle (zones, the chain, the move
    /// animations, UIBattle.MoveCardViewHome) with its zone and target zone, to find why a view ends out of place (it found ChainSource's cause).
    /// The patches are applied on the first use only.
    /// </summary>
    public static class ViewTrace
    {
        private static string s_Name;
        private static Harmony s_Harmony;
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public static string Command(string[] parts)
        {
            string arg = parts.Length > 1 ? string.Join(" ", parts, 1, parts.Length - 1) : "";
            if (arg == "off" || arg.Length == 0) { s_Name = null; return "view trace off"; }
            s_Name = arg;
            if (s_Harmony == null)
            {
                s_Harmony = new Harmony("hexrevival.viewtrace");
                HarmonyMethod pre = new HarmonyMethod(typeof(ViewTrace), "Pre"), post = new HarmonyMethod(typeof(ViewTrace), "Post");
                int n = 0;
                foreach (MethodBase m in Targets())
                {
                    try { s_Harmony.Patch(m, prefix: pre, postfix: post); n++; }
                    catch (Exception e) { Debug.LogWarning("[HexRevival] [ViewTrace] " + m.DeclaringType.Name + "." + m.Name + ": " + e.Message); }
                }
                return "tracing " + arg + " (" + n + " methods patched)";
            }
            return "tracing " + arg;
        }

        /// <summary>Dev: "viewinfo &lt;card name&gt;" = where the client shows that card's view, and where its home is.</summary>
        public static string Info(string name)
        {
            UIBattle ub = UIBattle.Instance;
            if (ub == null) return "no battle";
            IDictionary views = typeof(UIBattle).GetField("m_CardViews", Any).GetValue(ub) as IDictionary;
            string res = "";
            FieldInfo anims = typeof(UIBattle).GetField("m_CardAnimationManagers", Any);
            IDictionary am = anims != null ? anims.GetValue(ub) as IDictionary : null;
            foreach (DictionaryEntry e in views)
            {
                GoCardView v = e.Value as GoCardView;
                if (v == null || v.Card == null || v.Card.Name == null || v.Card.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                GoCardZone home = typeof(UIBattle).GetMethod("GetCardViewHome", Any, null, new[] { typeof(GoCardView) }, null).Invoke(ub, new object[] { v }) as GoCardZone;
                object mgr = am != null && am.Contains(v) ? am[v] : null;
                res += e.Key + " " + v.Card.Name + " cli=" + v.Card.Collection + " zone=" + (v.CardZone != null ? v.CardZone.name : "null") + " target=" + (v.TargetCardZone != null ? v.TargetCardZone.name : "null")
                    + " home=" + (home != null ? home.name : "null") + " pos=" + v.transform.position + " scale=" + v.transform.localScale + " parent=" + (v.transform.parent != null ? v.transform.parent.name : "-")
                    + " anim=" + (mgr != null ? mgr.ToString() : "none") + "\n";
            }
            return res.Length > 0 ? res : "no view " + name;
        }

        private static IEnumerable<MethodBase> Targets()
        {
            yield return AccessTools.Method(typeof(UIBattle), "MoveCardViewHome", new[] { typeof(GoCardView), typeof(bool), typeof(bool), typeof(IAnimationGroup) });
            foreach (string n in new[] { "AddCard", "RemoveCard", "InsertCard" })
                foreach (Type t in new[] { typeof(GoCardZone), typeof(GoChainView), typeof(GoWarzoneCollectionView) })
                {
                    MethodInfo m = t.GetMethod(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (m != null) yield return m;
                }
            foreach (string n in new[] { "AddAbilityInstanceWithCard", "RemoveAbilityInstance", "RemoveCardAndAbility" })
                yield return AccessTools.Method(typeof(GoChainView), n);
            foreach (Type t in new[] { typeof(BattleAnimationMoveCardLerp), typeof(BattleAnimationMoveCardInstant), typeof(BattleAnimationCardState) })
                foreach (string n in new[] { "OnStart", "OnFinish", "OnEnd", "OnComplete" })
                {
                    MethodInfo m = t.GetMethod(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (m != null) yield return m;
                }
            yield return AccessTools.PropertySetter(typeof(GoCardView), "TargetCardZone");
            yield return AccessTools.Method(typeof(UIBattle), "OnAbilityPushedOnChain");
        }

        /// <summary>The traced card's view among the call's instance and arguments (an animation: its GoCardView field).</summary>
        private static GoCardView Find(object instance, object[] args)
        {
            List<object> all = new List<object>();
            if (instance != null) all.Add(instance);
            if (args != null) all.AddRange(args);
            foreach (object o in all)
            {
                GoCardView v = o as GoCardView;
                if (v == null && o != null && !(o is UnityEngine.Object))
                    foreach (FieldInfo f in AccessTools.GetDeclaredFields(o.GetType().BaseType ?? o.GetType()))
                        if (f.FieldType == typeof(GoCardView)) { v = f.GetValue(o) as GoCardView; if (v != null) break; }
                if (v == null && o != null && !(o is UnityEngine.Object))
                    foreach (FieldInfo f in AccessTools.GetDeclaredFields(o.GetType()))
                        if (f.FieldType == typeof(GoCardView)) { v = f.GetValue(o) as GoCardView; if (v != null) break; }
                if (v != null && v.Card != null && v.Card.Name != null && v.Card.Name.IndexOf(s_Name, StringComparison.OrdinalIgnoreCase) >= 0) return v;
            }
            return null;
        }

        private static string Z(GoCardZone z) { return z != null ? z.name : "null"; }

        private static void Log(string when, MethodBase m, object instance, object[] args)
        {
            if (s_Name == null) return;
            try
            {
                GoCardView v = Find(instance, args);
                if (v == null && args != null && args.Length == 1 && args[0] is Game.Shared.AbilityPushedOnChainSessionEventArgs)
                {
                    Game.Shared.AbilityPushedOnChainSessionEventArgs a = (Game.Shared.AbilityPushedOnChainSessionEventArgs)args[0];
                    v = UIBattle.Instance != null ? UIBattle.Instance.GetCardView(a.SourceCardId) : null;
                    // Every push, whatever its card (a card just created may have no name yet).
                    Debug.Log("[HexRevival] [ViewTrace] f" + Time.frameCount + " " + when + " push " + a.SourceCardId + " ability " + a.AbilityTemplateId + " instance " + a.AbilityInstanceId
                        + " ignores=" + a.IgnoresChain + " | view=" + (v != null ? "#" + v.GetInstanceID() + " name='" + (v.Card != null ? v.Card.Name : "?") + "' cardIn=" + (v.Card != null ? v.Card.Collection.ToString() : "?")
                        + " zone=" + Z(v.CardZone) + " target=" + Z(v.TargetCardZone) : "none"));
                    return;
                }
                if (v == null) return;
                StringBuilder sb = new StringBuilder();
                sb.Append("[HexRevival] [ViewTrace] f").Append(Time.frameCount).Append(' ').Append(when).Append(' ').Append(m.DeclaringType.Name).Append('.').Append(m.Name);
                if (instance is GoCardZone) sb.Append(" on ").Append(((GoCardZone)instance).name);
                if (args != null) foreach (object a in args) if (a is GoCardZone || a is bool || a is long) sb.Append(" arg=").Append(a is GoCardZone ? Z((GoCardZone)a) : a.ToString());
                sb.Append(" | zone=").Append(Z(v.CardZone)).Append(" target=").Append(Z(v.TargetCardZone)).Append(" pos=").Append(v.transform.position).Append(" scale=").Append(v.transform.localScale.x.ToString("0.00"))
                  .Append(" view#").Append(v.GetInstanceID()).Append(v.IsTemporary() ? " temp" : "").Append(" cardIn=").Append(v.Card.Collection).Append("(").Append((int)v.Card.Collection).Append(")");
                if (when == "pre " && (m.Name == "AddAbilityInstanceWithCard" || m.Name == "OnAbilityPushedOnChain"))
                {
                    // Who asked (the animation and the event behind it).
                    System.Diagnostics.StackFrame[] fr = new System.Diagnostics.StackTrace().GetFrames();
                    sb.Append(" | from");
                    for (int i = 2; fr != null && i < fr.Length && i < 14; i++) { MethodBase b = fr[i].GetMethod(); if (b != null) sb.Append(' ').Append(b.DeclaringType != null ? b.DeclaringType.Name : "?").Append('.').Append(b.Name); }
                    if (args != null && args.Length == 1 && args[0] is Game.Shared.AbilityPushedOnChainSessionEventArgs)
                    {
                        Game.Shared.AbilityPushedOnChainSessionEventArgs e = (Game.Shared.AbilityPushedOnChainSessionEventArgs)args[0];
                        sb.Append(" | instance=").Append(e.AbilityInstanceId).Append(" ignores=").Append(e.IgnoresChain).Append(" secondary=").Append(e.SecondaryAbility);
                    }
                }
                Debug.Log(sb.ToString());
            }
            catch (Exception e) { Debug.LogWarning("[HexRevival] [ViewTrace] " + e.Message); }
        }

        public static void Pre(MethodBase __originalMethod, object __instance, object[] __args) { Log("pre ", __originalMethod, __instance, __args); }
        public static void Post(MethodBase __originalMethod, object __instance, object[] __args) { Log("post", __originalMethod, __instance, __args); }
    }
}
