using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Game.Client;
using Game.Client.Campaign;
using Game.Shared;
using Game.Shared.Campaign.Messages;
using Game.Shared.Domain;
using Game.Shared.Eval.Data;
using Game.Shared.Mechanics;
using Reckoning.Game;
using Reckoning.Game.Conversations;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// AZ1 dungeons (Castle Crayburn, the Tranquil Dream, Fort Romor, the Usurper, the Smoldering
    /// Dead, Devonshire Keep) and AZ2 dungeons (Brutecrown Bluff, the Great Machine Graveyard, the
    /// Kraken, the Ruins of Kukatan), played as the game's DUNGEON campaigns: their own map (the
    /// client's prefab "campaign/az0N/&lt;dungeon&gt;/prefabs/nodes"), entered from their zone's map node.
    ///
    /// The game's DungeonTemplates only list the rooms; what the server did in each room is lost.
    /// Each room is rebuilt here as a list of steps (a conversation, a battle and its success / fail
    /// conversation), from the conversation and encounter names (Src.Game) and the let's plays
    /// (Src.Video, see docs/PROGRESSION.md). A lost battle costs a dungeon life (3, more with some
    /// talents, Src.Game TalentManager.GetTotalDungeonLives) and the room can be tried again; the last
    /// life lost ends the run (the client's "dungeon failed" window). Castle Crayburn, the starter
    /// dungeon, has no life limit.
    ///
    /// One run at a time per champion (campaign id DunBase + champion), saved in HexRevival.dungeons.txt.
    /// </summary>
    public static class Dungeons
    {
        public const string CrayburnId = "5bcba43a-95c7-44b4-ba09-a3555a5edf05";
        public const string UsurperId = "39f31d36-c96d-4858-a581-6bc4dfc90b5f";
        public const string GraveyardId = "c875a374-7871-4a51-bb2e-cca8d5061ae2";

        /// <summary>Dungeon campaign ids: DunBase + champion (panoramas below, quests above).</summary>
        internal const ulong DunBase = 1500000;
        public static bool IsDunCamp(ulong id) { return id >= DunBase && !Quests.IsQuestCamp(id); }

        // ------------------------------------------------------------------
        // Dungeon content
        // ------------------------------------------------------------------

        /// <summary>
        /// One step of a room. Names may hold tokens, resolved per champion and run:
        /// {R} race ("Shin'hare"), {F} faction ("Underworld" / "Ardent"), {C} the room's dream creature,
        /// {D} its difficulty, {RANK} the creature's rank, {FORM} Sister Midnight's form, {SHEP} who
        /// died before the Shepherd's Rest, {ALLY} / {RIVAL} / {RIVAL2} the Brutecrown gnolls (and {ALLYN} / {RIVALN} /
        /// {RIVAL2N} their scene number). {?X:yes:no} = "yes" if X is a cleared room, the champion's faction or a
        /// run var set to "1", else "no". "a|b" = first name found. A name may also be a template id.
        /// </summary>
        private class Step
        {
            public string Conv, Enc, Success, Fail, Reward;
            public string[] Requires = new string[0];  // rooms that must be cleared first
            public bool RequireAny;                     // one of them is enough
            public string[] Excludes = new string[0];  // the step is gone once one of these rooms is cleared
            // Dialogue choices (ServerScriptEvent of the conversation's answers): event -> the battle's
            // encounter (null: the step's own), Skip (no battle, the step is done) or Stay (nothing happens).
            // Two events fired in the same conversation can be listed together: "a+b".
            public Dictionary<string, string> On;
            public string Else;                         // outcome when the conversation fired none of them
            public Dictionary<string, string> OnReward; // event -> reward of that battle
            public Dictionary<string, string> OnSuccess;// event -> success conversation of that battle
            public string Sets;                         // "var=value" (tokens allowed) recorded when the step is done
        }

        private const string Skip = "<skip>", Stay = "<leave>";

        private class Room
        {
            public string Id;
            public List<Step> Steps = new List<Step>();
            public bool Final;                          // clearing it finishes the dungeon
        }

        private class Def
        {
            public string Key, Id, Name, Folder, AZ1Node, Start;
            public string Zone = "AZ1";                 // zone of the map node (AZ1Node is that zone's node)
            public string FolderPath { get { return "campaign/" + (Zone == "AZ1" ? "az01" : "az02") + "/" + Folder; } }
            public bool Starter;                        // Castle Crayburn: lost battles are fought again
            public Dictionary<string, Room> Rooms = new Dictionary<string, Room>();
            public Dictionary<string, HashSet<string>> Edges;
            public HashSet<string> Forks = new HashSet<string>();   // prefab nodes flagged as path forks (UIDungeonMapNodeData.IsPathFork)
            public string NodesPrefab { get { return FolderPath + "/prefabs/nodes"; } }
            public string BackgroundPrefab { get { return FolderPath + "/prefabs/background"; } }
            // Public campaign vars the conversations test (Src.Game TestCampaignState): var -> room whose clearing sets it to 1.
            public Dictionary<string, string> Flags = new Dictionary<string, string>();
            public Def Add(string id, params Step[] steps) { Rooms[id] = new Room { Id = id, Steps = new List<Step>(steps) }; return this; }
            public Def Final(string id) { Rooms[id].Final = true; return this; }
            public Def Flag(string var, string room) { Flags[var] = room; return this; }
            /// <summary>Prefab nodes with nothing behind them in the game data: never shown (see the Usurper's NodeG).</summary>
            public HashSet<string> Unused = new HashSet<string>();
            public Def Hide(string id) { Unused.Add(id); return this; }
        }

        private static Step Talk(string conv) { return new Step { Conv = conv }; }

        /// <summary>The usual room: "&lt;prefix&gt;&lt;title&gt;" conversation, battle, "... Success" / "... Fail".</summary>
        private static Step Fight(string prefix, string title, string enc, string reward)
        {
            return new Step { Conv = prefix + title, Enc = enc, Success = prefix + title + " Success", Fail = prefix + title + " Fail", Reward = reward };
        }

        private static readonly string[] Creatures = { "Turtle", "Skarn", "Spider", "Bear", "Eagle" };
        private static readonly string[] Forms = { "Retribution", "Conquest", "Savagery", "Instinct", "Cunning" };
        private static readonly string[] DreamRooms = { "NodeB", "NodeC", "NodeD", "NodeE", "NodeF" };

        /// <summary>The dream creature of a Tranquil Dream room (same order as Creatures), null for the other rooms.</summary>
        private static string DreamCreature(string room)
        {
            int i = room != null ? Array.IndexOf(DreamRooms, room) : -1;
            return i >= 0 ? Creatures[i] : null;
        }

        /// <summary>Dev name check (all creatures in every room, see below).</summary>
        private static bool s_DevAllNames;

        private static List<Def> s_Defs;

        private static List<Def> Defs()
        {
            if (s_Defs != null) return s_Defs;
            s_Defs = new List<Def>();

            // Castle Crayburn, the starter dungeon of every race (Src.Game: "Crayburn Castle - <race> - ..."
            // conversations and "<race> Tutorial ..." battles; the tower's race guide gives the quest).
            const string cc = "Crayburn Castle - {R} - ";
            s_Defs.Add(new Def { Key = "crayburn", Id = CrayburnId, Name = "Castle Crayburn", Folder = "crayburncastle", Start = "WatchTower", Starter = true }
                // The quest is given and turned in at the hometown (see Hometown): "Quest Start" / "Quest End" are said there.
                .Add("WatchTower", Talk(cc + "The Watchtower"))
                .Add("Drawbridge", Talk(cc + "The Drawbridge"))
                .Add("CastleGate", Fight(cc, "Castle Gatehouse", "{R} Tutorial Castle Gatehouse", "crayburn/CastleGate"))
                .Add("InnerBailey", Talk(cc + "Inner Bailey"))
                .Add("TowerGate", Fight(cc, "Tower Gatehouse", "{R} Tutorial Tower Gatehouse", "crayburn/TowerGate"))
                .Add("PenworthTower", Fight(cc, "Tower of Penworth", "{R} Tutorial Tower of Penworth", "crayburn/PenworthTower"))
                .Final("PenworthTower"));

            // The Tranquil Dream (Node 40): the Tipi, then Sister Midnight's dream; five dream creatures in
            // random rooms, harder with each one (Src.Video), then Sister Midnight in a random form.
            Def td = new Def { Key = "tranquildream", Id = "d657fcad-9dbe-4acc-bb62-2495fd4a4628", Name = "The Tranquil Dream", Folder = "tranquildream", AZ1Node = "Node040", Start = "NodeA" }
                .Add("NodeA", Talk("Tranquil Dream - Wigwam"))
                .Add("NodeG", Talk("Tranquil Dream - Sister Midnight"),
                    new Step { Conv = "Tranquil Dream - Sister Midnight 2", Enc = "Tranquil Dream Sister Midnight Form of {FORM}", Success = "Tranquil Dream - Sister Midnight 2 Success", Fail = "Tranquil Dream - Sister Midnight 2 Fail", Reward = "tranquildream/midnight", Requires = DreamRooms })
                .Final("NodeG");
            foreach (string r in DreamRooms)
                td.Add(r, new Step { Conv = "Tranquil Dream - The Dream {C}", Enc = "Tranquil Dream {C} {D}", Success = "Tranquil Dream - The Dream {C} Success", Fail = "Tranquil Dream - The Dream {C} Fail", Reward = "tranquildream/rank{RANK}" });
            s_Defs.Add(td);

            // Fort Romor (Node 11, Underworld quest). The template's rooms (Stables, Barracks, Command Post,
            // Defense) are not the prefab's node names: they are NodeB to NodeE in the template's order, which
            // matches the gate's description (Src.Game: Barracks north, Command Post northwest, Stables
            // northeast). Each room's foe is its conversation's speaker (the template's encounter list is
            // shifted by one room, as in the Usurper's).
            const string fr = "Fort Romor - ";
            s_Defs.Add(new Def { Key = "fortromor", Id = "d1461f76-6483-4514-b24b-a499fb65a209", Name = "Fort Romor", Folder = "fortromor", AZ1Node = "Node011", Start = "Node001" }
                .Add("NodeA", Talk(fr + "Ruined Gate - Entrance"))
                .Add("NodeB", Fight(fr, "Stables", fr + "Legionnaire of Gawaine", "fortromor/Stables"))
                .Add("NodeC", Fight(fr, "Barracks", fr + "Rhonwen", "fortromor/Barracks"))
                .Add("NodeD", Fight(fr, "Command Post", fr + "Commander Hawthorne", "fortromor/CmdPost"))
                .Add("NodeE", Defense("Lord Benjamin", 1), Defense("Lord Alexander", 2), Defense("Lord Adam", 3))
                .Final("NodeE"));

            // The Usurper (Node 8, Ardent quest): the Bleak Citadel, Ghuuhg (Hall of Vermin) and / or Mistsim
            // (Chamber of Awakening), Finanif at the Shepherd's Rest, then Verrev.
            const string us = "Usurper - ";
            s_Defs.Add(new Def { Key = "usurper", Id = UsurperId, Name = "The Usurper", Folder = "theusurper", AZ1Node = "Node008", Start = "Entrance" }
                .Add("Entrance", Talk(us + "Entrance"))
                .Add("NodeA", new Step { Conv = us + "Gates of the Bleak Citadel", Enc = "Usurper Gates Of The Bleak Citadel", Success = us + "Gates of the Bleak Citadel Success", Fail = us + "Gates of the Bleak Citadel Success Fail", Reward = "usurper/NodeA" })
                .Add("NodeB", Fight(us, "Grimskull Hall", "Usurper Grimskull Hall", "usurper/NodeB"))
                .Add("NodeC", Fight(us, "Hall of Vermin", "Usurper Hall of Vermin", "usurper/NodeC"))
                .Add("NodeD", Fight(us, "Chamber of Awakening", "Usurper Chamber of Awakening", "usurper/NodeD"))
                .Add("NodeE", new Step { Conv = us + "Shepherd's Rest", Enc = "Usurper Shepherd's Rest {SHEP} Dead", Success = us + "Shepherd's Rest Success", Fail = us + "Shepherd's Rest Fail", Reward = "usurper/NodeE", Requires = new[] { "NodeC", "NodeD" }, RequireAny = true })
                // Verrev is fought in Last Rites, right after its dialogue (Src.Video: MyHotStream Ardent 2017-03-22, the
                // "Last Rites" room's window stays open behind the Prepare for Battle screen). The template's node
                // events are shifted by one node there (NodeG "The Banshee" fires the Last Rites battle, NodeF the
                // Shepherd's Rest one); The Banshee's own conversation and encounter are not in the game data.
                .Add("NodeF", new Step { Conv = us + "Last Rites", Enc = "Usurper Last Rites", Success = us + "Last Rites Success", Fail = us + "Last Rites Fail", Reward = "usurper/NodeF" })
                .Final("NodeF")
                // The Banshee (NodeG, past Last Rites): the prefab's last node, with no conversation or encounter of its own
                // in the game data (dungeon audit, 1.2.4). Shown, it flashed on the map as Verrev fell, just before the
                // dungeon closed (Stigro 2026-11-07, who remembers players looking for its trigger): never shown now.
                .Hide("NodeG"));

            // The Smoldering Dead (Node 24): King Edmund III's burial vault (entrance battle by faction).
            const string sd = "The Smoldering Dead - ";
            s_Defs.Add(new Def { Key = "smoldering", Id = "a8d2ad0e-306e-4d07-9cd1-e4d7c82cdf1c", Name = "The Smoldering Dead", Folder = "smolderingdead", AZ1Node = "Node024", Start = "NodeA" }
                .Add("NodeA", new Step { Conv = sd + "Entrance", Enc = "The Smoldering Dead Entrance ({F})|The Smoldering Dead Entrance to Raqqar ({F})", Success = sd + "Entrance Success - {F}", Fail = sd + "Entrance Fail", Reward = "smoldering/NodeA" })
                .Add("NodeB", Fight(sd, "Tomb of the Rose Knights", "The Smoldering Dead Tomb of the Rose Knights", "smoldering/NodeB"))
                .Add("NodeC", With(Fight(sd, "Crypt of the Thorn Knight", "The Smoldering Dead Crypt of the Thorn Knight", "smoldering/NodeC"),
                    "start_encounter", null, "choice_wake", null, "choice_leave", Stay))
                .Add("NodeD", Fight(sd, "Hall of Relics", "The Smoldering Dead Hall of Relics", "smoldering/NodeD"))
                .Add("NodeF", Fight(sd, "Haunted Hallway", "The Smoldering Dead Haunted Hallway", "smoldering/NodeF"))
                .Add("NodeG", Talk(sd + "Entrance to the Burial Vault"), Fight(sd, "Burial Vault of King Edmund III", "The Smoldering Dead Burial Vault of King Edmund III", "smoldering/NodeG"))
                .Final("NodeG"));

            // Devonshire Keep (Node 68): battles "Devonshire Keep <room letter>", two in the Oratory.
            const string dk = "Devonshire Keep - ";
            s_Defs.Add(new Def { Key = "devonshire", Id = "f380cf2b-99b9-4971-886c-f5f9bf3b310c", Name = "Devonshire Keep", Folder = "devonshirekeep", AZ1Node = "Node068", Start = "Node001" }
                .Add("Node001", Talk(dk + "Entrance"))
                .Add("NodeA", new Step { Conv = dk + "Courtyard", Enc = "Devonshire Keep A", Success = dk + "Courtyard Success - Hidden Path Unlocked", Fail = dk + "Courtyard Fail", Reward = "devonshire/NodeA" })
                .Add("NodeB", Talk(dk + "Watchtower"))
                .Add("NodeC", Fight(dk, "Stables", "Devonshire Keep C", "devonshire/NodeC"))
                .Add("NodeD", Fight(dk, "Chapel", "Devonshire Keep D", "devonshire/NodeD"))
                .Add("NodeE", Fight(dk, "Vestibule", "Devonshire Keep E", "devonshire/NodeE"))
                .Add("NodeF", Fight(dk, "Great Hall", "Devonshire Keep F", "devonshire/NodeF"))
                .Add("NodeG", Fight(dk, "Kitchen", "Devonshire Keep G", "devonshire/NodeG"))
                // The Oratory: prying the ruby out brings the burning zombies, leaving it the dead knight (Src.Game dialogue).
                .Add("NodeH", new Step { Conv = dk + "Oratory", Success = dk + "Oratory Success", Fail = dk + "Oratory Fail",
                    // (H2 is the burning zombies' battle: "Burning Mind", The Burning Zombie Board; H1 the knight's.)
                    On = new Dictionary<string, string> { { "zombie_fight", "Devonshire Keep H2" }, { "knight_fight", "Devonshire Keep H1" } },
                    OnReward = new Dictionary<string, string> { { "knight_fight", "devonshire/NodeH/1" }, { "zombie_fight", "devonshire/NodeH/2" } } })
                // The Minstrel's Gallery: the tripwires disabled, no battle.
                .Add("NodeI", With(Fight(dk, "Minstrel's Gallery", "Devonshire Keep I", "devonshire/NodeI"), "encounter_avoided", Skip, "encounter_triggered", null))
                .Add("NodeJ", Fight(dk, "Hall of Scribes", "Devonshire Keep J", "devonshire/NodeJ"))
                .Add("NodeK", Fight(dk, "Bower", "Devonshire Keep K", "devonshire/NodeK"))
                .Add("NodeL", Fight(dk, "Lord Devonshire's Bedchamber", "Devonshire Keep L", "devonshire/NodeL"))
                .Final("NodeL"));

            // ---- Adventure Zone 2 (Src.Game: the conversations' texts and events, the scenes' names) ----

            // Brutecrown Bluff (Node 2; Tezozo / Reese at the Highland Ridge): King Kazraga's three daughters beaten
            // (Burgg, Zagg, Vargar), then one of them chosen at her home. The champion plays as her against Nogg
            // Nogg ("In this encounter, you will be playing as her!"), meets a spurned sister at the Crumbling Gates,
            // then helps her overthrow Kazraga (his "In Game Conversation"s are played by the battle itself).
            const string bb = "Brutecrown Bluff - ";
            s_Defs.Add(new Def { Key = "brutecrown", Id = "b730906f-a446-4fe0-869a-147857e4396e", Name = "Brutecrown Bluff", Folder = "brutecrownbluff", Zone = "AZ2", AZ1Node = "Node002", Start = "NodeA" }
                .Add("NodeA", Talk(bb + "Highland Ridge - {F}"))
                .Add("NodeB", Fight(bb, "Stone Path", "Brutecrown Bluff B - Stone Path", "brutecrown/NodeB"))
                .Add("NodeC", Fight(bb, "Kildonan Circle", "Brutecrown Bluff C - Kildonan Circle", "brutecrown/NodeC"))
                .Add("NodeD", Fight(bb, "Pebble Hollow", "Brutecrown Bluff D - Pebble Hollow", "brutecrown/NodeD"))
                .Add("NodeE", Shed("NodeE", "Vargar", "Vargar's Shed", "NodeD"))
                .Add("NodeF", Shed("NodeF", "Burgg", "Burgg's Shanty", "NodeB"))
                .Add("NodeG", Shed("NodeG", "Zagg", "Zagg's Tent", "NodeC"))
                // H-1/2/3: the ally's battle, numbered as the "J-n (Helping <ally>)" scenes. Src.Game: H-1 plays the AI deck
                // "Brutecrown Bluff D" (Pebble Hollow, next to Vargar's Shed), H-2 deck "B" (Burgg's Shanty), H-3 deck "C"
                // (Zagg's Tent): the same order as J-1 Vargar, J-2 Burgg, J-3 Zagg.
                .Add("NodeH", new Step { Conv = bb + "Lair of Nogg Nogg", Enc = "Brutecrown Bluff H-{ALLYN} - Lair of the Beast", Success = bb + "Lair of Nogg Nogg - Success - {ALLY}", Fail = bb + "Lair of Nogg Nogg - Fail", Reward = "brutecrown/NodeH",
                    Requires = Sheds, RequireAny = true })
                // Both spurned sisters speak at the gates (Src.Video, KVC: ally Zagg -> Vargar, then Burgg).
                .Add("NodeI", Talk(bb + "Crumbling Gates - {RIVAL}"), Talk(bb + "Crumbling Gates - {RIVAL2}"))
                .Add("NodeJ", new Step { Conv = bb + "Castle Ruins", Enc = "Brutecrown Bluff J-{ALLYN} (Helping {ALLY}) - Castle Ruins", Success = bb + "Castle Ruins - Success - {ALLY}", Fail = bb + "Castle Ruins - Fail", Reward = "brutecrown/NodeJ" },
                    Talk(bb + "Castle Ruins - Success 2 - {F} - {ALLY}"))
                .Final("NodeJ"));

            // The Great Machine Graveyard (Node 44, the junkyard robot's quest): the Obsolete Junkyard Bot's head found at
            // the entrance; its legs (Scraptooth Hills), battery (Valley of Rubbish) and arms (the Great Heap) won, its torso
            // found in the Assembly Yard; then its three weapons, a Scrapborn daughter of Kazraga, and Scutt.
            const string gm = "Great Machine Graveyard - ";
            s_Defs.Add(new Def { Key = "machinegraveyard", Id = GraveyardId, Name = "Great Machine Graveyard", Folder = "greatmachinegraveyard", Zone = "AZ2", AZ1Node = "Node044", Start = "NodeA" }
                .Add("NodeA", Talk(gm + "Entrance"))
                .Add("NodeB", Fight(gm, "Scraptooth Hills", "Great Machine Graveyard B - Scraptooth Hills", "machinegraveyard/NodeB"))
                .Add("NodeC", Fight(gm, "Barking Cavern", "Great Machine Graveyard C - Barking Caverns", "machinegraveyard/NodeC"))
                .Add("NodeD", Fight(gm, "Valley of Rubbish", "Great Machine Graveyard D - Valley of Rubbish", "machinegraveyard/NodeD"))
                .Add("NodeE", Fight(gm, "Snarling Road", "Great Machine Graveyard E - Snarling Road", "machinegraveyard/NodeE"))
                .Add("NodeF", Roundabout())
                .Add("NodeG", Fight(gm, "Great Heap", "Great Machine Graveyard G - The Great Heap", "machinegraveyard/NodeG"))
                .Add("NodeH", Talk(gm + "Assembly Yard"))
                // The weapons (east, south-east, south of the yard). The bot installs each one where it is found: in the
                // original it was back in the Assembly Yard ("After <weapon>", else "Repeating if no new weapon"), which
                // would need a repeatable room; the bot follows the champion anyway (it speaks in the Colosseum).
                .Add("NodeI", Fight(gm, "Big Magnet Thing", "Great Machine Graveyard I - Big Magnet Thing", "machinegraveyard/NodeI"), Talk(gm + "Assembly Yard - After Magnet Shield"))
                .Add("NodeJ", Fight(gm, "Crusher", "Great Machine Graveyard J - The Crusher", "machinegraveyard/NodeJ"), Talk(gm + "Assembly Yard - After Big Bopper"))
                .Add("NodeK", Fight(gm, "Melting Pot", "Great Machine Graveyard K - Melting Pot", "machinegraveyard/NodeK"), Talk(gm + "Assembly Yard - After Slag Cannon"))
                // The sister spurned at Brutecrown Bluff, rebuilt by Scutt ("You make my stupid sister queen").
                // Both spurned sisters, one battle each (Src.Video, KVC four runs: ally Zagg -> Scrapborn Vargar, then Burgg).
                .Add("NodeM", new Step { Conv = gm + "Scraptooth Colosseum - Scrapborn {RIVAL}", Enc = "Great Machine Graveyard M{RIVALN} - Scraptooth Arena - {RIVAL}", Success = gm + "Scraptooth Colosseum Success", Fail = gm + "Scraptooth Colosseum Fail", Reward = "machinegraveyard/NodeM" },
                    new Step { Conv = gm + "Scraptooth Colosseum - Scrapborn {RIVAL2}", Enc = "Great Machine Graveyard M{RIVAL2N} - Scraptooth Arena - {RIVAL2}", Success = gm + "Scraptooth Colosseum Success", Fail = gm + "Scraptooth Colosseum Fail", Reward = "machinegraveyard/NodeM" })
                .Add("NodeN", Fight(gm, "Scraptooth Throne Room", "Great Machine Graveyard N - Scraptooth Throne Room", "machinegraveyard/NodeN"))
                .Flag("dross_key_found", "NodeC")      // the Barking Cavern's rusted key opens Dross' collar
                // NodeL: a prefab node off the Assembly Yard with no room in the dungeon template (Src.Game: no item, no
                // window text), never on the map (Src.Video: MHS Ardent 2018-02-09 [GOi3tlF184Y] 1:50, the Assembly Yard's
                // paths lead to the Colosseum, Big Magnet Thing, the Crusher and the Melting Pot only); shown as a bare
                // "NodeL" until 1.2.24 (mornox, 2026-11-08).
                .Hide("NodeL")
                .Final("NodeN"));

            // The Kraken (Node 19; Blue Sparrow / Renner): Portsmeare's mind-controlled villagers, the sail through the
            // storm to the sea hags' island, Queen Magaidh, Captain Bellamy's ghost ship, then the Kraken ("Kraken's Gold"
            // battles). The Town Square's library / armory bonus and the Algae Cave's cost -1 last for the dungeon (see
            // Effects). The sea hags' curses and the cards the tentacles void in the battles last until the end of the dungeon
            // (see DungeonLong).
            const string kr = "Kraken - ";
            s_Defs.Add(new Def { Key = "kraken", Id = "6b73c598-3b92-46ea-bd57-62ca564b2e57", Name = "The Kraken", Folder = "kraken", Zone = "AZ2", AZ1Node = "Node019", Start = "Node000" }
                .Add("Node000", Talk(kr + "Start"))
                // "Mayor Died" follows Mayor Galway's death in the battle (an event of the battle, unknown). Src.Video: he lives
                // in both runs (MHS UW 2017-05-25 [Q__u5q_9YV8] 10:32, MHS Ardent 2017-09-11 [sKtSmw8IfiA] 9:15): he lives here.
                .Add("NodeA", new Step { Conv = kr + "Mind Controlled Village", Enc = "Kraken's Gold A - Portsmere|Kraken's Gold - Portsmere", Success = kr + "Mind Controlled Village Success - Mayor Lived", Fail = kr + "Mind Controlled Village Fail", Reward = "kraken/NodeA" })
                .Add("NodeB", Talk(kr + "Town Square - {F}"))
                .Add("NodeD", Talk(kr + "Docks"))
                .Add("NodeE", Fight(kr, "The Storm", "Kraken's Gold E - Into the Storm", "kraken/NodeE"))
                .Add("NodeF", Fight(kr, "East Shore", "Kraken's Gold F - Crustac Ambush", "kraken/NodeF"))
                .Add("NodeG", Fight(kr, "Briny Cavern", "Kraken's Gold G - Sea Hag", "kraken/NodeG"))
                .Add("NodeH", new Step { Conv = kr + "Algae Cave", Reward = "kraken/NodeH" })   // "a couple of slime-covered coins": 200 gold (Src.Video)
                .Add("NodeI", Fight(kr, "South Shore", "Kraken's Gold I - Crustac Warlord", "kraken/NodeI"))
                .Add("NodeJ", Fight(kr, "Gulfweed Grotto", "Kraken's Gold J - The Siren", "kraken/NodeJ"))
                .Add("NodeK", Talk(kr + "Crystal Cavern"))
                .Add("NodeL", Fight(kr, "Palace of the Hag Queen", "Kraken's Gold L - Hag Queen", "kraken/NodeL"))
                .Add("NodeM", Talk(kr + "Dark Chamber"))
                .Add("NodeN", Talk(kr + "Haunted Shore"))
                .Add("NodeO", Fight(kr, "Ship Graveyard", "Kraken's Gold O - Ship Graveyard", "kraken/NodeO"))
                .Add("NodeP", Fight(kr, "Lair of The Kraken", "Kraken's Gold P - The Kraken", "kraken/NodeP"))
                .Final("NodeP"));

            // The Ruins of Kukatan (Node 40; Cressida / Sahas, ended with Myaa): the jungle, then the ruins. The dead
            // explorer's journal (Bone Thicket) reads the glyphs: with it the Mausoleum's trap is disabled, and the
            // Perilous Hallway and the Etchings are the glyphs' memory game ("(Memory)" battles, "Mini-game" outcomes);
            // without it, their traps. Then the goblin Lukaz on his behemoth, and laid low, at Echo Ridge. The Dead End's
            // Coins of Kismet and the Buzzing Tangle's Polyberry Pouch start every later game of the dungeon (see Effects).
            const string rk = "Ruins of Kukatan - ";
            const string journal = "{?NodeT:Has:Does Not Have}";
            s_Defs.Add(new Def { Key = "kukatan", Id = "d7dc66e5-a3e4-4713-92c9-68717ae87442", Name = "Ruins of Kukatan", Folder = "ruinsofkukatan", Zone = "AZ2", AZ1Node = "Node040", Start = "Node001" }
                .Add("Node001", Talk(rk + "Entrance"))
                .Add("NodeA", Fight(rk, "Stagnant Pool", "Ruins of Kukatan A - Stagnant Pool", "kukatan/NodeA"))
                .Add("NodeB", Fight(rk, "Ramshackle Bridge", "Ruins of Kukatan B - Ramshackle Bridge", "kukatan/NodeB"))
                .Add("NodeT", Talk(rk + "Bone Thicket"))
                .Add("NodeC", Fight(rk, "Kukatan River", "Ruins of Kukatan C - Kuroko River", "kukatan/NodeC"))
                .Add("NodeD", Talk(rk + "The Ruins"))
                .Add("NodeE", Talk(rk + "Dark Corridor - Player " + journal + " Journal"))
                // Explorers of the other faction. Src.Video: KVC part 9 (Vennen, Underworld) fights "Coyotle Explorers" (scene
                // F 01) at 39:35 then "Tomb of Lingerers - Underworld Success" 43:53; KVC part 4 (Ardent) "Tomb of Lingerers -
                // Ardent Success" 45:46: F 02 for the Ardent.
                .Add("NodeF", Fight(rk, "Tomb of Lingerers - {F}", "Ruins of Kukatan F {?Ardent:02:01} - Tomb of Lingerers", "kukatan/NodeF"))
                .Add("NodeG", Talk(rk + "Dead End"))
                .Add("NodeH", new Step { Conv = rk + "Mausoleum - Player " + journal + " Journal", Sets = "journalH={?NodeT:1:0}" })
                .Add("NodeI", Talk(rk + "Long Hallway - Player {?journalH:Used:Did Not Use} Journal in H"),
                    new Step { Enc = "Ruins of Kukatan {?journalH:I-2 - Perilous Hallway (Memory):I - Perilous Hallway}", Success = rk + "Long Hallway - {?journalH:Mini-game:Trap} Success", Fail = rk + "Long Hallway - {?journalH:Mini-game:Trap} Fail", Reward = "kukatan/NodeI" })
                // (the dump's J-2 scene name is cut short: "(Memory" without its parenthesis)
                .Add("NodeJ", new Step { Conv = rk + "Etchings of the Lost Ones - Player " + journal + " Journal",
                    Enc = "{?NodeT:Ruins of Kukatan J-2 Etchings of the Lost Ones (Memory:Ruins of Kukatan J - Etchings of the Lost Ones}",
                    Success = rk + "Etchings of the Lost Ones - {?NodeT:Mini-game:Trap} Success", Fail = rk + "Etchings of the Lost Ones - {?NodeT:Mini-game:Trap} Fail", Reward = "kukatan/NodeJ" })
                // A conversation room in the template, no K scene: its "Success" / "Fail" conversations are left out. Src.Video:
                // KVC part 4 48:51 and part 9 48:58 show "Blind Hollow" and go straight on to the Black Hall.
                .Add("NodeK", Talk(rk + "Blind Hollow"))
                .Add("NodeO", Fight(rk, "The Overgrowth", "Ruins of Kukatan O - The Overgrowth", "kukatan/NodeO"))
                .Add("NodeR", Fight(rk, "Lumbering Copse", "Ruins of Kukatan R - Lumbering Copse", "kukatan/NodeR"))
                .Add("NodeS", Talk(rk + "Buzzing Tangle"))
                .Add("NodeP", Fight(rk, "Ceremonial Altar", "Ruins of Kukatan P - Nibblin Ceremony", "kukatan/NodeP"))
                .Add("NodeQ", Fight(rk, "Tomb of Omens", "Ruins of Kukatan Q - Tomb of Omens", "kukatan/NodeQ"))
                .Add("NodeL", Fight(rk, "Black Hall", "Ruins of Kukatan L - Black Hall", "kukatan/NodeL"))
                .Add("NodeM", Fight(rk, "Forgotten Crypt", "Ruins of Kukatan M - Rear Entrance", "kukatan/NodeM"))
                // Lukaz riding high, then laid low, in one battle: Lukaz's power (Src.Game) plays the transition conversation
                // ("You belligerently busted my behemoth!") and turns him into Lukaz, Laid Low when his Behemoth leaves play;
                // beating him then ends the dungeon (StigroOP 2026-11-26: until 1.2.44, a second battle against Lukaz,
                // Laid Low followed). The game's "Laid Low" encounter is used for a battle lost after the transformation
                // (lukazlow, see OnGameEnded): PLACEHOLDER, not seen.
                .Add("NodeN", new Step { Conv = rk + "Echo Ridge", Enc = "Ruins of Kukatan {?lukazlow:N-1 - Echo Ridge (Lukaz, Laid Low):N-2 - Echo Ridge (Lukaz)}", Success = rk + "Echo Ridge Success", Fail = rk + "Echo Ridge Fail", Reward = "kukatan/NodeN" })
                .Final("NodeN"));
            return s_Defs;
        }

        /// <summary>The step with its dialogue choices: event, outcome, event, outcome...</summary>
        private static Step With(Step s, params string[] eventsAndOutcomes)
        {
            s.On = new Dictionary<string, string>();
            for (int i = 0; i + 1 < eventsAndOutcomes.Length; i += 2) s.On[eventsAndOutcomes[i]] = eventsAndOutcomes[i + 1];
            return s;
        }

        /// <summary>
        /// Fort Romor's defences: each room taken gives the Defense battles a "Choose ..." card (AI Only Cards, "Each
        /// opposing champion summons a ..."), offered on the battle panel ("CHOOSE A CARD TO BE USED IN YOUR NEXT
        /// BATTLE", client LocationType.ModChoiceEncounter). Src.Video: Vandersveldt part 68 (before Lord Benjamin:
        /// Sniper Tower, Hellshot Catapult, Castle Wall) and 69 (before Lord Alexander, the Sniper Tower used in the won
        /// battle is gone). Src.Game: the rooms' Success conversations (Stables: the catapult's pieces; Barracks: the
        /// armory's bows; Command Post: the wall, the third one).
        /// </summary>
        private static readonly string[][] Defences =
        {
            new[] { "NodeB", "ddf2923e-5b21-464e-9709-a8ea992cb818" },   // Stables -> Choose Hellshot Catapult
            new[] { "NodeC", "e1039036-fbc8-410b-a16f-372b99bdb1d4" },   // Barracks -> Choose Sniper Tower
            new[] { "NodeD", "6ce8a874-1469-43fa-a7f0-7174a985d389" },   // Command Post -> Choose Castle Wall
        };

        private const string DefenceList = "fortromor_defences";

        /// <summary>The defence cards the champion can choose from now (rooms taken, not used in a won battle yet).</summary>
        private static List<object> DefencesLeft(Run r)
        {
            List<object> res = new List<object>();
            if (r.Key != "fortromor") return res;
            foreach (string[] d in Defences)
                if (Cleared(r, d[0]) && !r.Vars.ContainsKey("defused:" + d[1])) res.Add(d[1]);
            return res;
        }

        private static Step Defense(string lord, int n)
        {
            string c = "Fort Romor - Defense of Fort Romor (" + lord + ")";
            return new Step { Conv = c, Enc = "Fort Romor - " + lord, Success = c + " Success", Fail = c + " Fail", Reward = "fortromor/Defense/" + n, Requires = new[] { "NodeB", "NodeC", "NodeD" } };
        }

        // Kazraga's daughters in the order of their scenes ("J-1 (Helping Vargar)", "M1 ... - Vargar"...), and their homes.
        private static readonly string[] Gnolls = { "Vargar", "Burgg", "Zagg" };
        private static readonly string[] Sheds = { "NodeE", "NodeF", "NodeG" };

        /// <summary>
        /// Brutecrown Bluff: a daughter's home, open once she is beaten. "accept_gnoll" makes her the ally (one
        /// only: the other homes close); "No, I want to talk to the other daughters first" leaves the room as it
        /// was, and the next visit plays the "Repeating conversation".
        /// </summary>
        private static Step Shed(string room, string gnoll, string home, string beatenIn)
        {
            Step s = With(Talk("Brutecrown Bluff - " + home + " - {?left." + room + ":Repeating:First} conversation"), "accept_gnoll", Skip);
            s.Else = Stay;
            s.Requires = new[] { beatenIn };
            s.Excludes = Array.FindAll(Sheds, x => x != room);
            s.Sets = "ally=" + gnoll;
            return s;
        }

        /// <summary>
        /// The Great Machine Graveyard's Roundabout: Dross, Scutt's chained pet. Killed, or freed with the Barking
        /// Cavern's key (free_dross): no battle. Freed by breaking his post (free_dross + alert_gnolls): the gnolls
        /// come, "Dross escaped!". His collar's trap blown (alert_gnolls): "nothing remains of Dross".
        /// </summary>
        private static Step Roundabout()
        {
            const string gm = "Great Machine Graveyard - ";
            Step s = With(new Step { Conv = gm + "Roundabout", Fail = gm + "Roundabout Fail", Reward = "machinegraveyard/NodeF" },
                "free_dross", Skip,
                "free_dross+alert_gnolls", "Great Machine Graveyard F - Roundabout",
                "alert_gnolls", "Great Machine Graveyard F 2 - Roundabout (AI goes first)");   // PLACEHOLDER: the blast's victim plays second
            s.OnSuccess = new Dictionary<string, string>
            {
                { "free_dross+alert_gnolls", gm + "Roundabout Success - Player chose 3" },
                { "alert_gnolls", gm + "Roundabout Success - Player chose 2 or 4" },
            };
            return s;
        }

        private static Def ByKey(string key) { return Defs().Find(d => d.Key == key); }

        /// <summary>Dungeon entered from an AZ1 map node (null if none).</summary>
        public static string AtNode(string zone, string node) { Def d = Defs().Find(x => x.Zone == zone && x.AZ1Node == node); return d != null ? d.Key : null; }

        /// <summary>The dungeon template id of a dungeon key (what quest objectives name).</summary>
        public static string IdOf(string key) { Def d = Defs().Find(x => x.Key == key); return d != null ? d.Id : null; }

        /// <summary>Paths of the dungeon's map, read from the client's prefab ("Path_A_B").</summary>
        private static Dictionary<string, HashSet<string>> Edges(Def d)
        {
            if (d.Edges != null) return d.Edges;
            d.Edges = new Dictionary<string, HashSet<string>>();
            try
            {
                GameObject prefab = Resources.Load(d.NodesPrefab) as GameObject;
                if (prefab != null)
                    foreach (Transform t in prefab.GetComponentsInChildren<Transform>(true))
                    {
                        UIDungeonMapNodeData nd = t.GetComponent<UIDungeonMapNodeData>();
                        if (nd != null && !d.Edges.ContainsKey(t.name)) d.Edges[t.name] = new HashSet<string>();
                        if (nd != null && nd.IsPathFork) d.Forks.Add(t.name);
                        string[] p = t.name.Split('_');
                        if (p.Length != 3 || p[0] != "Path") continue;
                        Link(d.Edges, p[1], p[2]);
                        Link(d.Edges, p[2], p[1]);
                    }
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Dungeons] " + d.Name + " map: " + e); }
            if (d.Edges.Count == 0) Debug.LogError("[HexRevival] [Dungeons] " + d.Name + ": no map nodes in " + d.NodesPrefab);
            return d.Edges;
        }

        private static void Link(Dictionary<string, HashSet<string>> e, string a, string b)
        {
            HashSet<string> s;
            if (!e.TryGetValue(a, out s)) e[a] = s = new HashSet<string>();
            s.Add(b);
        }

        // ------------------------------------------------------------------
        // Template lookups by name
        // ------------------------------------------------------------------

        private static Dictionary<string, string> s_Convs, s_Encs;

        private static void Index()
        {
            if (s_Convs != null) return;
            s_Convs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            s_Encs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            TemplateManager tm = Singleton<TemplateManager>.Instance;
            foreach (ConversationTemplate c in tm.ConversationTemplates.Values)
                if (c != null && !string.IsNullOrEmpty(c.m_Name) && !s_Convs.ContainsKey(c.m_Name.Trim())) s_Convs[c.m_Name.Trim()] = c.m_Id.ToString();
            foreach (SceneData s in tm.CampaignScenes.Values)
                if (s is EncounterScene && !string.IsNullOrEmpty(s.m_Name) && !s_Encs.ContainsKey(s.m_Name.Trim())) s_Encs[s.m_Name.Trim()] = s.m_Id.ToString();
        }

        /// <summary>Template id of the first name found ("a|b"), or of the id itself; null if none.</summary>
        private static string Lookup(Dictionary<string, string> index, string names, bool conv)
        {
            if (string.IsNullOrEmpty(names)) return null;
            Index();
            foreach (string n in names.Split('|'))
            {
                string id;
                if (index.TryGetValue(n.Trim(), out id) || index.TryGetValue(n.Trim().Replace("'", ""), out id)) return id;
                Guid g;
                if (IsGuid(n, out g))
                {
                    ResourceId rid = new ResourceId(g);
                    TemplateManager tm = Singleton<TemplateManager>.Instance;
                    SceneData sd;
                    if (conv ? tm.GetConversationTemplate(rid) != null : tm.CampaignScenes.TryGetValue(rid, out sd)) return rid.ToString();
                }
            }
            return null;
        }

        private static bool IsGuid(string s, out Guid g)
        {
            g = Guid.Empty;
            if (s == null || s.Length != 36) return false;
            try { g = new Guid(s); return true; } catch { return false; }
        }

        // ------------------------------------------------------------------
        // Runs (one per champion)
        // ------------------------------------------------------------------

        private class Run
        {
            public ulong Champ;
            public string Key;
            public string Last;                 // node the champion stands on
            public string ALoc;                 // room in progress
            public string Outcome;              // battle outcome conversation to show in ALoc
            public bool Lost;                   // battle lost: the run ends ("LOSE")
            public Dictionary<string, int> Steps = new Dictionary<string, int>();   // steps done per room
            public HashSet<string> Seen = new HashSet<string>();                     // "room:step" conversations seen before the battle
            public Dictionary<string, string> Vars = new Dictionary<string, string>();
            public List<string> VisitedNodes = new List<string>();
            public List<string> VisitedPaths = new List<string>();
            public ulong CampId { get { return DunBase + Champ; } }
            public Def Def { get { return ByKey(Key); } }
        }

        private static Dictionary<ulong, Run> s_Runs;
        private static string FilePath { get { return Saves.File("dungeons.txt"); } }

        /// <summary>Dungeon lives of the champion (Src.Game: 3, plus the talents' modifiers).</summary>
        private static int Lives(ulong champ)
        {
            try { champion_bits c = Champions.Get(champ); if (c != null) return Singleton<Game.Shared.Talents.TalentManager>.Instance.GetTotalDungeonLives(c); }
            catch (Exception e) { Debug.LogWarning("[HexRevival] [Dungeons] lives: " + e.Message); }
            return 3;
        }

        private static int Losses(Run r) { string v; int n; return r.Vars.TryGetValue("losses", out v) && int.TryParse(v, out n) ? n : 0; }

        /// <summary>Forgets the loaded runs (another save was selected).</summary>
        public static void Reset() { s_Runs = null; s_Battle = null; }

        private static Run Get(ulong champ)
        {
            Load();
            Run r;
            return s_Runs.TryGetValue(champ, out r) && r.Def != null ? r : null;
        }

        /// <summary>Champions with a run (Champions.NextId).</summary>
        internal static IEnumerable<ulong> ChampionsWithRuns() { Load(); return new List<ulong>(s_Runs.Keys); }

        /// <summary>True while the champion is inside a dungeon.</summary>
        public static bool InDungeon(ulong champ) { return Get(champ) != null; }

        /// <summary>How dungeons.txt is read (Saves.SpecsOf, before the login).</summary>
        internal static HexRevival.SaveFile.Spec FileSpec(string path) { return new HexRevival.SaveFile.Spec { Path = path, Valid = line => { ulong c; string[] p = line.Split('|'); return p.Length >= 11 && ulong.TryParse(p[0], out c); }, MayBeEmpty = true }; }

        // File: champ|key|last|aloc|outcome|lost|room:n,..|seen,..|k=v,..|visitedNodes,..|visitedPaths,..
        private static void Load()
        {
            if (s_Runs != null) return;
            s_Runs = new Dictionary<ulong, Run>();
            try
            {
                foreach (string line in SaveFile.Lines(FileSpec(FilePath)))
                {
                    // An unreadable line is skipped (it used to stop the loading of the runs after it, which the next save
                    // then erased).
                    try
                    {
                        string[] p = line.Split('|');
                        if (p.Length < 11) continue;
                        Run r = new Run { Champ = ulong.Parse(p[0]), Key = p[1], Last = Null(p[2]), ALoc = Null(p[3]), Outcome = Null(p[4]), Lost = p[5] == "1" };
                        foreach (string s in List(p[6])) { int i = s.LastIndexOf(':'); if (i > 0) r.Steps[s.Substring(0, i)] = int.Parse(s.Substring(i + 1)); }
                        r.Seen.UnionWith(List(p[7]));
                        foreach (string s in List(p[8])) { int i = s.IndexOf('='); if (i > 0) r.Vars[s.Substring(0, i)] = s.Substring(i + 1); }
                        r.VisitedNodes.AddRange(List(p[9]));
                        r.VisitedPaths.AddRange(List(p[10]));
                        // Runs from before 1.2.3: Last Rites was a dialogue only (the battle was in The Banshee). Not won yet:
                        // Last Rites is played again, battle included.
                        if (r.Key == "usurper" && !r.Vars.ContainsKey("lastrites"))
                        {
                            r.Vars["lastrites"] = "1";
                            if (!r.Steps.ContainsKey("NodeG")) { r.Steps.Remove("NodeF"); r.Seen.Remove("NodeF:0"); }
                            r.Steps.Remove("NodeG");
                        }
                        if (!r.Vars.ContainsKey("mercnode")) PickMercNode(r);   // runs from before 1.2.19
                        // Runs from before 1.2.49 whose challenge was drawn on a room played with the scene's own deck.
                        string mn;
                        if (r.Vars.TryGetValue("mercnode", out mn) && mn != "-" && RoomOf(r, mn) != null && !Cleared(r, mn)
                            && RoomOf(r, mn).Steps.Exists(st => st.Enc != null && SceneDeckFor(st.Enc))) PickMercNode(r);
                        // Runs from before 1.2.45, between the two Lukaz battles: the battle left is against Lukaz, Laid Low.
                        int lukaz;
                        if (r.Key == "kukatan" && r.Steps.TryGetValue("NodeN", out lukaz) && lukaz == 1)
                        {
                            r.Steps.Remove("NodeN");
                            r.Seen.Remove("NodeN:1");
                            r.Vars["lukazlow"] = "1";
                        }
                        s_Runs[r.Champ] = r;
                    }
                    catch (Exception e) { Debug.LogError("[HexRevival] [Dungeons] unreadable line skipped: " + line + " (" + e.Message + ")"); }
                }
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Dungeons] load: " + e); }
        }

        /// <summary>
        /// The run's mercenary challenge room (the client's "/merc_node_ch": the room's map marker turns to its mercenary
        /// state once the player has a party slot, UIDungeonMapNode.IsMercNode). A battle won there by a party mercenary
        /// counts as one of the challenges that mercenary needs for its next level (see Mercenaries.AddChallenge).
        /// Which room: PLACEHOLDER, one battle room of the run drawn at random (not the final one); the original server
        /// chose it, no video shows the marker (the runs with mercenaries are AZ2 ones, KVC). Castle Crayburn has none.
        /// </summary>
        private static void PickMercNode(Run r)
        {
            Def d = r.Def;
            List<string> rooms = new List<string>();
            if (d != null && !d.Starter)
                foreach (Room room in d.Rooms.Values)
                    if (!room.Final && room.Steps.Exists(st => st.Enc != null) && !room.Steps.Exists(st => st.Enc != null && SceneDeckFor(st.Enc)))
                        rooms.Add(room.Id);
            r.Vars["mercnode"] = rooms.Count > 0 ? rooms[UnityEngine.Random.Range(0, rooms.Count)] : "-";
        }

        /// <summary>
        /// True when an encounter of that name (its tokens matching any value) gives the human player a deck of its own:
        /// the champion and mercenaries do not play, so the room cannot be a mercenary challenge (Brutecrown Bluff's Lair of
        /// Nogg Nogg, "you will be playing as her": GooseChase 2026-12-09, the challenge was drawn there and counted won).
        /// </summary>
        private static bool SceneDeckFor(string encNames)
        {
            Index();
            TemplateManager tm = Singleton<TemplateManager>.Instance;
            foreach (string n in encNames.Split('|'))
            {
                // Regex.Escape turns "{ALLYN}" into "\{ALLYN}": any token matches anything.
                string pattern = "^" + System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Escape(n.Trim()), @"\\\{[A-Z0-9]+}", ".*") + "$";
                foreach (KeyValuePair<string, string> kv in s_Encs)
                {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(kv.Key, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
                    SceneData sd;
                    Guid g;
                    if (IsGuid(kv.Value, out g) && tm.CampaignScenes.TryGetValue(new ResourceId(g), out sd) && HumanSceneDeck(sd as EncounterScene)) return true;
                }
            }
            return false;
        }

        /// <summary>True when the scene's human player has a deck of the scene's own.</summary>
        internal static bool HumanSceneDeck(EncounterScene es)
        {
            if (es == null || es.m_EncounterPlayers == null) return false;
            foreach (EncounterPlayer p in es.m_EncounterPlayers)
                if (p != null && !p.m_IsAI && p.m_EncounterDeck.IsValid) return true;
            return false;
        }

        private static string MercNode(Run r)
        {
            string n;
            return r.Vars.TryGetValue("mercnode", out n) && n != "-" && RoomOf(r, n) != null && !Cleared(r, n) ? n : null;
        }

        private static string Null(string s) { return s == "" ? null : s; }
        private static string[] List(string s) { return s.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries); }

        private static void Save()
        {
            if (s_Runs == null) return;
            try
            {
                List<string> lines = new List<string>();
                foreach (Run r in s_Runs.Values)
                {
                    List<string> steps = new List<string>(), vars = new List<string>();
                    foreach (KeyValuePair<string, int> kv in r.Steps) steps.Add(kv.Key + ":" + kv.Value);
                    foreach (KeyValuePair<string, string> kv in r.Vars) vars.Add(kv.Key + "=" + kv.Value);
                    lines.Add(string.Join("|", new[] { r.Champ.ToString(), r.Key, r.Last ?? "", r.ALoc ?? "", r.Outcome ?? "", r.Lost ? "1" : "0",
                        string.Join(",", steps.ToArray()), string.Join(",", new List<string>(r.Seen).ToArray()), string.Join(",", vars.ToArray()),
                        string.Join(",", r.VisitedNodes.ToArray()), string.Join(",", r.VisitedPaths.ToArray()) }));
                }
                SaveFile.WriteLines(FilePath, lines);
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Dungeons] save: " + e); }
        }

        private static Run NewRun(ulong champ, Def d)
        {
            Load();
            Run r = new Run { Champ = champ, Key = d.Key, Last = d.Start };
            if (d.Key == "tranquildream")
            {
                // Each dream creature has its room (Src.Game: the dungeon template's items "004 - Dream Turtle" NodeB,
                // Skarn NodeC, Spider NodeD, Bear NodeE, Eagle NodeF); Sister Midnight's form is drawn for each run.
                foreach (string room in DreamRooms) r.Vars["c:" + room] = DreamCreature(room);
                r.Vars["form"] = Forms[UnityEngine.Random.Range(0, Forms.Length)];
            }
            if (d.Key == "usurper") r.Vars["lastrites"] = "1";   // new layout (see Load)
            r.VisitedNodes.Add(d.Start);
            PickMercNode(r);
            s_Runs[champ] = r;
            Save();
            Debug.Log("[HexRevival] [Dungeons] champion " + champ + " enters " + d.Name);
            return r;
        }

        private static void EndRun(Run r)
        {
            s_Runs.Remove(r.Champ);
            Save();
        }

        // ------------------------------------------------------------------
        // Rooms
        // ------------------------------------------------------------------

        private static Room RoomOf(Run r, string node) { Room room; return node != null && r.Def.Rooms.TryGetValue(node, out room) ? room : null; }
        private static int Done(Run r, string node) { int n; return r.Steps.TryGetValue(node, out n) ? n : 0; }

        /// <summary>Every step done (a map node without content is always cleared: entrances, forks).</summary>
        private static bool Cleared(Run r, string node) { Room room = RoomOf(r, node); return room == null || Done(r, node) >= room.Steps.Count; }

        /// <summary>
        /// The way past the room is open: its neighbours are revealed. A room is passed once every step is done, except a
        /// step that needs other rooms first (Sister Midnight's battle after the five dreams): the way to them is open from
        /// the step before. A room with several steps used to open after the first: one Scrapborn sister beaten and the
        /// other lost, the Throne Room could be entered (GooseChase, 2026-12-22).
        /// </summary>
        private static bool Opened(Run r, string node)
        {
            return Cleared(r, node) || (Done(r, node) > 0 && Current(r, node).Requires.Length > 0);
        }

        private static Step Current(Run r, string node)
        {
            Room room = RoomOf(r, node);
            int n = Done(r, node);
            return room != null && n < room.Steps.Count ? room.Steps[n] : null;
        }

        private static bool Available(Run r, Step s)
        {
            if (s == null) return true;
            foreach (string q in s.Excludes) if (Cleared(r, q)) return false;
            if (s.Requires.Length == 0) return true;
            int cleared = 0;
            foreach (string q in s.Requires) if (Cleared(r, q)) cleared++;
            return s.RequireAny ? cleared > 0 : cleared == s.Requires.Length;
        }

        /// <summary>
        /// Visible map nodes: the entrance, and the neighbours of every room passed. The rooms already played stay on the
        /// map with what they opened, even past a room not finished (runs from before 1.2.51, see Opened).
        /// </summary>
        private static HashSet<string> Visible(Run r)
        {
            Dictionary<string, HashSet<string>> edges = Edges(r.Def);
            HashSet<string> vis = new HashSet<string> { r.Def.Start };
            foreach (KeyValuePair<string, int> kv in r.Steps) if (kv.Value > 0 && !r.Def.Unused.Contains(kv.Key)) vis.Add(kv.Key);
            Queue<string> todo = new Queue<string>(vis);
            while (todo.Count > 0)
            {
                string n = todo.Dequeue();
                if (!Opened(r, n)) continue;
                HashSet<string> next;
                if (edges.TryGetValue(n, out next))
                    foreach (string m in next)
                        if (!r.Def.Unused.Contains(m) && vis.Add(m)) todo.Enqueue(m);
            }
            return vis;
        }

        /// <summary>
        /// Runs from before 1.2.51 whose champion already walked past a room not finished (see Opened): back to the nearest
        /// room on the map, usually the one left to win.
        /// </summary>
        private static void BackToMap(Run r, HashSet<string> vis)
        {
            if (r.ALoc != null) { vis.Add(r.ALoc); return; }   // a room in progress is played to its end
            if (r.Last == null || vis.Contains(r.Last)) return;
            Dictionary<string, HashSet<string>> edges = Edges(r.Def);
            HashSet<string> seen = new HashSet<string> { r.Last };
            Queue<string> todo = new Queue<string>(seen);
            string back = null;
            while (back == null && todo.Count > 0)
            {
                HashSet<string> next;
                if (!edges.TryGetValue(todo.Dequeue(), out next)) continue;
                foreach (string m in next)
                {
                    if (vis.Contains(m)) { back = m; break; }
                    if (seen.Add(m)) todo.Enqueue(m);
                }
            }
            string from = r.Last;
            r.Last = back ?? r.Def.Start;
            r.VisitedNodes.Remove(from);
            r.VisitedPaths.RemoveAll(p => Array.IndexOf(p.Split('_'), from) >= 0);
            Debug.Log("[HexRevival] [Dungeons] " + from + " is not open yet: back to " + r.Last);
            Save();
        }

        /// <summary>Champion values used in the names: race, faction.</summary>
        private static string Resolve(Run r, string node, string s)
        {
            if (s == null || s.IndexOf('{') < 0) return s;
            champion_bits c = Champions.Get(r.Champ);
            ERace race = c != null ? c.Race : ERace.Human;
            string v, faction = race.GetFaction() == EFactions.Underworld ? "Underworld" : "Ardent";
            s = s.Replace("{R}", race == ERace.ShinHare ? "Shin'hare" : race.ToString());
            s = s.Replace("{F}", faction);
            // Runs started before 1.2.3 drew the creatures' rooms at random: the room decides.
            if (r.Key == "tranquildream" && DreamCreature(node) != null && !s_DevAllNames) s = s.Replace("{C}", DreamCreature(node));
            else if (r.Vars.TryGetValue("c:" + node, out v)) s = s.Replace("{C}", v);
            if (s.Contains("{FORM}")) s = s.Replace("{FORM}", Form(r));
            if (s.Contains("{RANK}") || s.Contains("{D}"))
            {
                // Rank of the next dream creature: 1 + the creatures already beaten (Src.Video: rewards grow with it).
                int rank = 1;
                foreach (string room in DreamRooms) if (Cleared(r, room)) rank++;
                rank = Math.Min(rank, DreamRooms.Length);
                // Its strength follows the rank too, whatever the tale's answer (Src.Video: 12, 12, 18, 18, 24
                // health = Easy, Easy, Medium, Medium, Hard in two runs with different creature orders and answers).
                string d = rank <= 2 ? "Easy" : rank <= 4 ? "Medium" : "Hard";
                s = s.Replace("{RANK}", rank.ToString()).Replace("{D}", d);
            }
            if (s.Contains("{SHEP}"))
            {
                // Ghuuhg is the Hall of Vermin's foe, Mistsim the Chamber of Awakening's (Src.Game: their fail conversations).
                bool g = Cleared(r, "NodeC"), m = Cleared(r, "NodeD");
                s = g && m ? s.Replace("{SHEP}", "Both") : s.Replace("{SHEP} Dead", g ? "Ghuuhg Dead" : "Mistsim Dead|" + s.Replace("{SHEP} Dead", "Mistism Dead"));
            }
            if (s.Contains("{ALLY") || s.Contains("{RIVAL"))
            {
                string ally = Ally(r), rival = Rival(ally, 0), rival2 = Rival(ally, 1);
                s = s.Replace("{ALLYN}", GnollN(ally)).Replace("{ALLY}", ally).Replace("{RIVAL2N}", GnollN(rival2)).Replace("{RIVAL2}", rival2)
                     .Replace("{RIVALN}", GnollN(rival)).Replace("{RIVAL}", rival);
            }
            return CondToken.Replace(s, m => Holds(r, m.Groups[1].Value, faction) ? m.Groups[2].Value : m.Groups[3].Value);
        }

        /// <summary>{?X:yes:no}, see Step.</summary>
        private static readonly Regex CondToken = new Regex(@"\{\?([^:{}]+):([^:{}]*):([^{}]*)\}");

        private static bool Holds(Run r, string x, string faction)
        {
            string v;
            if (RoomOf(r, x) != null) return Cleared(r, x);
            return x == faction || (r.Vars.TryGetValue(x, out v) && v == "1");
        }

        /// <summary>The daughter the champion helps at Brutecrown Bluff (her home's step), kept for the Graveyard.</summary>
        private static string Ally(Run r)
        {
            string v;
            if (r.Vars.TryGetValue("ally", out v)) return v;
            return Quests.Flag(r.Champ, "brutecrown:ally") ?? Gnolls[0];   // Brutecrown Bluff not played: PLACEHOLDER (Vargar)
        }

        /// <summary>
        /// The two spurned daughters (n = 0, 1), met at the Crumbling Gates and, rebuilt by Scutt, in the Graveyard's
        /// Colosseum, in the scenes' order (Src.Video, KVC: ally Zagg -> Vargar then Burgg; the order for the other
        /// allies is not seen).
        /// </summary>
        private static string Rival(string ally, int n)
        {
            List<string> others = new List<string>(Gnolls);
            others.Remove(ally);
            return others[n];
        }

        private static string GnollN(string gnoll) { return (Array.IndexOf(Gnolls, gnoll) + 1).ToString(); }

        private static int Points(Run r, string room) { string v; int n; return r.Vars.TryGetValue("pts:" + room, out v) && int.TryParse(v, out n) ? n : 0; }

        /// <summary>
        /// Sister Midnight's form, "an echo of your will" (Src.Game): from the total points of the five tales'
        /// answers (Src.Video: MyHotStream total 6 -> Conquest twice, total 11 -> Retribution; JBStevenson 2018
        /// total 8 -> Savagery; the "What did you learn?" answer does not count). Cunning and Instinct were never
        /// seen: their totals (12-13, 14-15) and the limits between the seen ones are PLACEHOLDER.
        /// Drawn at random when the answers are unknown.
        /// </summary>
        private static string Form(Run r)
        {
            int total = 0, known = 0;
            foreach (string room in DreamRooms) { int p = Points(r, room); if (p > 0) { total += p; known++; } }
            if (known == DreamRooms.Length) return FormsByPoints[Math.Min(FormsByPoints.Length - 1, Math.Max(0, (total - 5) * FormsByPoints.Length / 11))];
            string v;
            return r.Vars.TryGetValue("form", out v) ? v : Forms[0];
        }

        private static readonly string[] FormsByPoints = { "Conquest", "Savagery", "Retribution", "Cunning", "Instinct" };   // totals 5-7, 8-9, 10-11, 12-13, 14-15

        /// <summary>Dialogue choice made in the room's conversation, as its outcome (encounter names, Skip, Stay); null if none.</summary>
        private static string Choice(Run r, string room, Step s, out string evt)
        {
            evt = null;
            string outcome;
            if (s == null || s.On == null) return null;
            if (!r.Vars.TryGetValue("choice:" + room, out evt)) return s.Else;
            if (!s.On.TryGetValue(evt, out outcome)) return null;
            return outcome ?? s.Enc;
        }

        /// <summary>Encounter of a step (the one chosen in the dialogue if any).</summary>
        private static string StepEnc(Run r, string room, Step s)
        {
            if (s == null) return null;
            string evt, c = Choice(r, room, s, out evt);
            if (c == Skip || c == Stay) return null;
            return Enc(r, room, c ?? s.Enc);
        }

        private static string Conv(Run r, string node, string names) { return Lookup(s_Convs, Resolve(r, node, names), true); }
        private static string Enc(Run r, string node, string names) { return Lookup(s_Encs, Resolve(r, node, names), false); }

        // ------------------------------------------------------------------
        // GameplayState sent to the client
        // ------------------------------------------------------------------

        private static GameplayState BuildState(Run r)
        {
            Index();
            Def d = r.Def;
            HashSet<string> vis = Visible(r);
            BackToMap(r, vis);
            GameplayState gs = new GameplayState();
            gs.CampID = r.CampId;
            gs.ChampID = r.Champ;
            gs.TempType = "DUNGEON";
            gs.PayGroups = new PayableGroup[0];
            gs.ALoc = r.ALoc;
            gs.LastNode = r.Last;
            gs.CurState = r.Lost && r.Outcome == null ? "LOSE" : "EXPLORE";
            gs.Started = "2020-01-01T00:00:00Z";
            gs.Champions = new List<Champion>();
            gs.Flags = new Dictionary<string, object>();
            gs.VisLocs = new List<Location>();
            gs.LocNodes = new List<Node>();
            gs.Encounters = new List<Game.Shared.Eval.Data.Encounter>();
            foreach (string n in Edges(d).Keys)
            {
                Step s = Current(r, n);
                bool visible = vis.Contains(n);
                Dictionary<string, object> l = new Dictionary<string, object>();
                l["name"] = n;
                l["node"] = n;
                l["visible"] = visible;
                l["enabled"] = visible && Available(r, s);
                l["completed"] = s == null || !Available(r, s);
                l["repeatable"] = false;
                l["allow_cancel"] = true;
                l["type"] = "Empty";
                if (r.ALoc == n && r.Outcome != null)
                {
                    // Battle just ended: its success / fail conversation opens by itself.
                    l["type"] = "Convo";
                    l["conversationId"] = r.Outcome;
                    l["completed"] = false;
                    l["autostart"] = true;
                }
                else if (s != null && Available(r, s))
                {
                    string conv = Conv(r, n, s.Conv), enc = StepEnc(r, n, s);
                    int step = Done(r, n);
                    if (conv != null && (enc == null || !r.Seen.Contains(n + ":" + step)))
                    {
                        l["type"] = "Convo";
                        l["conversationId"] = conv;
                    }
                    else if (enc != null)
                    {
                        // Battle (after its conversation, it starts by itself).
                        l["type"] = "Encounter";
                        l["encounter"] = enc;
                        if (r.Key == "fortromor" && n == "NodeE" && DefencesLeft(r).Count > 0)
                        {
                            // Battle panel with the defence cards to choose from (the list is in the public state).
                            l["type"] = "ModChoiceEncounter";
                            l["modlistId"] = "/" + DefenceList;
                        }
                        l["autostart"] = conv != null || step > 0;
                        Dictionary<string, object> ed = new Dictionary<string, object>();
                        ed["encscene"] = enc;
                        gs.Encounters.Add(new Game.Shared.Eval.Data.Encounter(enc, ed));
                    }
                }
                gs.VisLocs.Add(new Location(l));
                // A path fork without a room (Fort Romor's Node6-8, the Usurper's Fork1-2) is a FORK node: the client
                // draws no location marker and nothing can be clicked (as DEFAULT it was a green "NODE7" with an
                // empty window). The Smoldering Dead's NodeB is flagged a fork but is a room: it stays a location.
                string type = d.Forks.Contains(n) && !d.Rooms.ContainsKey(n) ? "FORK" : "DEFAULT";
                gs.LocNodes.Add(new Node(n, new Dictionary<string, object> { { "id", n }, { "type", type } }));
            }
            Dictionary<string, object> pub = new Dictionary<string, object>();
            pub["CampaignGroup"] = d.Zone;
            foreach (KeyValuePair<string, string> f in d.Flags) if (Cleared(r, f.Value)) pub[f.Key] = 1;
            pub["visited_nodes"] = new List<object>(r.VisitedNodes.ToArray());
            pub["visited_paths"] = new List<object>(r.VisitedPaths.ToArray());
            pub["quest_nodes"] = new List<object>();
            if (r.Key == "fortromor") pub[DefenceList] = DefencesLeft(r);
            string mercNode = MercNode(r);
            if (mercNode != null) pub["merc_node_ch"] = mercNode;
            // Castle Crayburn (Src.Game "/IsStarterDungeon"): no back button (it would abandon the run:
            // there is no map to go back to yet) and no deck editing. The home button keeps the run.
            if (d.Starter) pub["IsStarterDungeon"] = true;
            gs.PublicState = new QueryState(pub);
            return gs;
        }

        private static CampSummary Summary(ulong campId, Def d)
        {
            TemplateTypeInfo info = new TemplateTypeInfo(d.Name, "DUNGEON", null, false, false, "", "", d.BackgroundPrefab, d.NodesPrefab, d.Id);
            return new CampSummary(campId, info, CampaignType.DUNGEON, GameClient.Instance.PlayerProfile.ReckoningID, d.Name, true, 1, null);
        }

        private static void Answer(Run r, ClientCampaignManager.StateCallback callback)
        {
            if (r == null) return;
            Campaign.Deliver(r.CampId, BuildState(r), callback);
        }

        // ------------------------------------------------------------------
        // Entering and leaving
        // ------------------------------------------------------------------

        /// <summary>The champion enters a dungeon (from its AZ1 node, or Castle Crayburn for a new champion).</summary>
        public static void Enter(ulong champ, string key)
        {
            Def d = ByKey(key);
            if (d == null) return;
            Run r = Get(champ);
            if (r == null || r.Key != key) r = NewRun(champ, d);
            GameplayState gs = BuildState(r);
            Campaign.Notify(r.CampId, champ, "area_dungeon", "DUNGEON", gs);
        }

        /// <summary>The champion is inside a dungeon.</summary>
        public static bool InRun(ulong champ) { return Get(champ) != null; }

        /// <summary>
        /// A champion who has not left the map's first node yet starts in Castle Crayburn (as in the original game).
        /// Returns the state of the run, or null if the champion plays the AZ1 map.
        /// </summary>
        public static GameplayState Current(ulong champ, bool newChampion)
        {
            Run r = Get(champ);
            if (r == null && newChampion && Quests.Flag(champ, "dungeon:" + CrayburnId) == null && !QuestSim.Active)
                r = NewRun(champ, ByKey("crayburn"));
            return r != null ? BuildState(r) : null;
        }

        /// <summary>Leaves the dungeon for the AZ1 map (forfeit, lost run, or finished).</summary>
        private static void Leave(Run r, string reason)
        {
            Debug.Log("[HexRevival] [Dungeons] champion " + r.Champ + " leaves " + r.Def.Name + " (" + reason + ")");
            QuestSim.Note("  leaves " + r.Def.Name + " (" + reason + ")");
            EndRun(r);
            if (r.Def.Starter && Hometown.Active(r.Champ)) { Campaign.EnterHome(r.Champ, "return_parent"); return; }
            Campaign.ReturnToArea(r.Champ, r.Def.Starter ? null : r.Def.Zone, r.Def.AZ1Node);
        }

        private static void Finish(Run r)
        {
            Def d = r.Def;
            Quests.OnDungeonDone(r.Champ, d.Id);
            // The hometown's quest giver gives the castle's reward (Hometown); champions who started before it, here.
            if (d.Key == "crayburn" && !Hometown.Active(r.Champ)) Progression.OnCrayburnDone(r.Champ);
            if (d.Key == "brutecrown") Quests.SetFlag(r.Champ, "brutecrown:ally", Ally(r));   // her spurned sister waits in the Graveyard
            Campaign.OnDungeonDone(r.Champ, d.Zone, d.AZ1Node);
            Leave(r, "finished");
        }

        // ------------------------------------------------------------------
        // ClientCampaignManager entry points (dungeon campaign ids, see Campaign)
        // ------------------------------------------------------------------

        /// <summary>
        /// A dungeon's summary (the client's campaign zone loads its map from it). The client can still hold the id of a
        /// run that is over (its zone is reopened with the id it had before: back from a battle, a transition queued behind
        /// a reward window, the champion's last campaign): without a summary its zone gives up ("OnStartUp_GetSummary
        /// failed to return a summary", g00dbye 2026-12-02) and the champion cannot be played. Such an id gets the
        /// starting dungeon's summary, so the zone loads, and its state request (QueryState) takes the champion where he is.
        /// </summary>
        public static void GetSummary(ulong campId, List<CampSummary> res)
        {
            Run r = Get(campId - DunBase);
            if (r == null) Debug.LogWarning("[HexRevival] [Dungeons] summary of " + campId + ": champion " + (campId - DunBase) + " has no run (" + RunList() + ")");
            res.Add(Summary(campId, r != null ? r.Def : ByKey("crayburn")));
        }

        /// <summary>The runs in progress, for the log.</summary>
        private static string RunList()
        {
            Load();
            List<string> l = new List<string>();
            foreach (Run x in s_Runs.Values) l.Add(x.Champ + ":" + x.Key);
            return l.Count > 0 ? "runs " + string.Join(", ", l.ToArray()) : "no run";
        }

        public static void ActiveInfos(ulong champ, List<TemplateInfo> res)
        {
            Run r = Get(champ);
            if (r != null) res.Add(new TemplateInfo(r.CampId, CampaignType.DUNGEON, GameClient.Instance.PlayerProfile.ReckoningID, r.Def.Name, 1, null));
        }

        public static void QueryState(ulong campId, ClientCampaignManager.StateCallback callback)
        {
            Run r = Get(campId - DunBase);
            if (r != null) { Answer(r, callback); return; }
            // No run any more (over while the client still held its id, see GetSummary): wherever the champion is now, as
            // when he is played from the champion list (his hometown, a new run of the castle for a new champion, his map).
            // It was the AZ1 map before, whatever the champion's zone or hometown.
            NoRun(campId, "state", callback);
        }

        /// <summary>A request for a dungeon id without a run: the champion is sent where he is (see QueryState).</summary>
        private static void NoRun(ulong campId, string what, ClientCampaignManager.StateCallback callback)
        {
            ulong champ = campId - DunBase;
            Debug.LogWarning("[HexRevival] [Dungeons] " + what + " of " + campId + ": no run, the champion goes where he is");
            Campaign.QueryCurrentCampaign(champ, gs =>
            {
                if (gs.CampID == campId) { if (callback != null) callback(gs); }   // a run of this id was started again
                else Campaign.Notify(gs.CampID, champ, "return_parent", gs.GetCampaignType().ToString(), gs);
            });
        }

        public static void Forfeit(ulong campId)
        {
            Run r = Get(campId - DunBase);
            if (r == null) { NoRun(campId, "forfeit", null); return; }
            if (r.Def.Starter) { Debug.Log("[HexRevival] [Dungeons] forfeit ignored in " + r.Def.Name); return; }
            Leave(r, r.Lost ? "lost" : "forfeit");
        }

        public static void StartLocation(ulong campId, string location, ClientCampaignManager.StateCallback callback)
        {
            Run r = Get(campId - DunBase);
            if (r == null) { NoRun(campId, "location", callback); return; }
            if (!r.Lost && location != null && Visible(r).Contains(location) && Available(r, Current(r, location)))
            {
                r.ALoc = location;
                r.Last = location;
                Save();
            }
            Answer(r, callback);
        }

        public static void SendEvent(ulong campId, string evt, object[] args, ClientCampaignManager.StateCallback callback)
        {
            Run r = Get(campId - DunBase);
            if (r == null) { NoRun(campId, "event " + evt, callback); return; }
            string arg0 = args != null && args.Length > 0 && args[0] != null ? args[0].ToString() : null;
            if (evt != "visit_path") Debug.Log("[HexRevival] [Dungeons] event " + evt + (arg0 != null ? " " + arg0 : "") + " in " + r.ALoc);
            string room = r.ALoc;
            if (evt == "start")
            {
                Campaign.NoteStartArgs(args);
                // Fort Romor: the defence card chosen on the battle panel (first argument, a card template id).
                r.Vars.Remove("defence");
                if (arg0 != null && DefencesLeft(r).Contains(arg0)) r.Vars["defence"] = arg0;
            }
            switch (evt)
            {
                case "visit_node":
                    if (arg0 != null && !r.VisitedNodes.Contains(arg0)) r.VisitedNodes.Add(arg0);
                    if (arg0 != null) r.Last = arg0;
                    break;
                case "pass_node":
                    if (arg0 != null) r.Last = arg0;
                    break;
                case "visit_path":
                    foreach (string p in Campaign.EventStrings(args)) if (!r.VisitedPaths.Contains(p)) r.VisitedPaths.Add(p);
                    break;
                case "conv_done":
                case "empty_done":
                case "accept":
                    if (room == null) break;
                    if (r.Outcome != null)
                    {
                        // End of the battle's outcome conversation.
                        bool wonBattle = r.Vars.ContainsKey("won");
                        r.Vars.Remove("won");
                        r.Outcome = null;
                        if (!wonBattle) ShowLives(r);
                        r.ALoc = null;              // lost run: "LOSE", the client shows the dungeon lost window
                        if (wonBattle && AfterStep(r, room)) return;
                        break;
                    }
                    Step s = Current(r, room);
                    if (s == null) { r.ALoc = null; break; }
                    string choiceEvt, choice = Choice(r, room, s, out choiceEvt);
                    if (choice == Stay)
                    {
                        // Left without doing anything: the room stays as it was ({?left.<room>:..} for the next visit).
                        r.Vars.Remove("choice:" + room);
                        r.Vars["left." + room] = "1";
                        r.ALoc = null;
                        break;
                    }
                    if (choice != Skip && evt == "conv_done" && StepEnc(r, room, s) != null)
                    {
                        // Conversation before the battle seen: the battle comes next.
                        r.Seen.Add(room + ":" + Done(r, room));
                        break;
                    }
                    r.Vars.Remove("choice:" + room);
                    StepDone(r, room);
                    r.ALoc = null;
                    if (AfterStep(r, room)) return;
                    break;
                case "start":
                {
                    Step st = room != null ? Current(r, room) : null;
                    string enc = StepEnc(r, room, st);
                    if (enc != null) StartBattle(r, room, st, enc);
                    break;
                }
                case "enc_cancel":
                case "cancel":
                    r.ALoc = null;
                    break;
                default:
                {
                    // Dialogue events: the choices that change the room, the Dream's tale answers.
                    Step cur = room != null ? Current(r, room) : null;
                    if (cur != null && cur.On != null)
                    {
                        // An answer may fire two events (the Roundabout's "free_dross" then "alert_gnolls"): their
                        // pair is the choice when the step lists it; an event fired again keeps the choice.
                        string prev;
                        bool had = r.Vars.TryGetValue("choice:" + room, out prev);
                        if (had && cur.On.ContainsKey(prev + "+" + evt)) r.Vars["choice:" + room] = prev + "+" + evt;
                        else if (cur.On.ContainsKey(evt) && !(had && Array.IndexOf(prev.Split('+'), evt) >= 0)) r.Vars["choice:" + room] = evt;
                    }
                    string fx;
                    if (EventEffects.TryGetValue(evt, out fx)) r.Vars["fx:" + fx] = "1";
                    int pts = evt == "one_point_answer" ? 1 : evt == "two_point_answer" ? 2 : evt == "three_point_answer" ? 3 : 0;
                    if (pts > 0 && room != null) r.Vars["pts:" + room] = pts.ToString();
                    break;
                }
            }
            Save();
            Answer(r, callback);
        }

        /// <summary>The room's current step is done (its Sets var recorded, as things stand now).</summary>
        private static void StepDone(Run r, string room)
        {
            Step s = Current(r, room);
            string kv = s != null ? Resolve(r, room, s.Sets) : null;
            int i = kv != null ? kv.IndexOf('=') : -1;
            if (i > 0) r.Vars[kv.Substring(0, i)] = kv.Substring(i + 1);
            // A conversation step's own reward (the Kraken's Algae Cave coins), once per champion.
            if (s != null && s.Enc == null && s.Reward != null) Progression.OnCampaignConversationDone(r.Champ, Resolve(r, room, s.Reward));
            string fx;
            if (s != null && s.Enc == null && RoomEffects.TryGetValue(r.Def.Key + "/" + room, out fx)) r.Vars["fx:" + fx] = "1";
            r.Steps[room] = Done(r, room) + 1;
            if (r.Def.Key == "machinegraveyard") GraveyardQuest(r, room);
        }

        /// <summary>
        /// Starting hand of the Ruins of Kukatan's glyph puzzles ("(Memory)" battles). "Solve the Glyphs" lays the glyphs: 3 on its
        /// first turn in both puzzles (Src.Video: KVC part 4 [EZBSXKhjI4Q], Perilous Hallway 22:56 three glyphs, then 4, then 5;
        /// Etchings of the Lost Ones 46:40 three, then 6, then 7), then "a card for each hidden counter" (3 or 5 at the start, one
        /// more each turn; Src.Game). Its template's hand is the usual 7 (Src.Game): it drew every glyph at once, and in the
        /// Perilous Hallway lost at once for an empty deck (mornox, 2026-11-08). The scene's "Player Win Condition" ability
        /// (73eb53fb...) is not in the game data: the server's. "Remember the Glyphs" (the player's runes, all in play) draws
        /// nothing. PLACEHOLDER only for the Tomb of Omens' glyphs (seven counters), never seen: 3 as the others.
        /// </summary>
        public static int StartingHand(Player player, int size)
        {
            string name = player != null && player.m_ChampionCard != null && player.m_ChampionCard.m_CardTemplate != null ? player.m_ChampionCard.m_CardTemplate.m_Name : null;
            return name == "Solve the Glyphs" ? 3 : name == "Remember the Glyphs" ? 0 : size;
        }

        /// <summary>
        /// The junkyard robot's quest (Quests.Graveyard), from the Graveyard's own talks (Src.Game): the robot head found at the
        /// Entrance gives it ("Are you offering to help me if I reassemble the rest of you?"), the Assembly Yard repairs the
        /// robot, and each weapon counts once installed (Big Magnet Thing, the Crusher, the Melting Pot, after their battle).
        /// Src.Video: MHS Ardent 2018-01-30 [9MbvTElf-vg], the quest in the tracker right after the robot head's talk; 2018-02-09
        /// [GOi3tlF184Y] 1:50, "Repair the junkyard robot" done after the Assembly Yard, the three "(Optional)" weapons open.
        /// </summary>
        private static void GraveyardQuest(Run r, string room)
        {
            if (room == "NodeA") Quests.Start(r.Champ, Quests.Graveyard);
            else if (room == "NodeH") Quests.CompleteLoc(r.Champ, Quests.Graveyard, "Repair");
            else if (Cleared(r, room) && room == "NodeI") Quests.CompleteLoc(r.Champ, Quests.Graveyard, "Opt_Shield");
            else if (Cleared(r, room) && room == "NodeJ") Quests.CompleteLoc(r.Champ, Quests.Graveyard, "Opt_Bopper");
            else if (Cleared(r, room) && room == "NodeK") Quests.CompleteLoc(r.Champ, Quests.Graveyard, "Opt_Cannon");
        }

        /// <summary>A step was done: the next one starts by itself (same room), or the dungeon is finished. True if the dungeon was left.</summary>
        private static bool AfterStep(Run r, string room)
        {
            Room rm = RoomOf(r, room);
            if (rm != null && rm.Final && Cleared(r, room)) { Save(); Finish(r); return true; }
            Step next = Current(r, room);
            if (next != null && Available(r, next) && (Conv(r, room, next.Conv) != null || StepEnc(r, room, next) != null))
                r.ALoc = room;
            return false;
        }

        // ------------------------------------------------------------------
        // Battles
        // ------------------------------------------------------------------

        private class Battle { public Run Run; public string Room; public Step Step; public string Reward, Success, Enc, Merc; }
        private static Battle s_Battle;

        /// <summary>The run of the battle in progress, null outside a dungeon battle.</summary>
        private static Run BattleRun() { Battle b = s_Battle; return b != null && Campaign.BattleChampion == b.Run.Champ ? b.Run : null; }

        /// <summary>
        /// The run as the campaign server described it to the session (InstantiateChampionCard's dungeonIntTacData): a champion
        /// with this data "is in a dungeon" for the cards' conditions (Corinth the Iconoclast's party passive), and the
        /// dungeon talents read it (War Path: +1 health per win...). Null outside a dungeon battle.
        /// </summary>
        public static Dictionary<string, int> BattleData()
        {
            Run r = BattleRun();
            if (r == null) return null;
            string v;
            int wins, inRow = 0;
            r.Vars.TryGetValue("wins", out v);
            int.TryParse(v, out wins);
            // Defeats in a row on this same encounter ("room:count").
            if (r.Vars.TryGetValue("lostat", out v) && v.StartsWith(s_Battle.Room + ":")) int.TryParse(v.Substring(s_Battle.Room.Length + 1), out inRow);
            return new Dictionary<string, int>
            {
                { "DungeonWins", wins }, { "DungeonLosses", Losses(r) }, { "DungeonConseqLosses", inRow },
                { "DungeonLives", Math.Max(1, Lives(r.Champ) - Losses(r)) },
            };
        }

        /// <summary>
        /// Run variable of the "until end of dungeon" effects for whoever plays the battle in progress: the game keys them by
        /// champion (a mercenary has its own deck, hence its own list). Null when there is none to keep: outside a dungeon, or
        /// when the scene gives the player its own deck.
        /// </summary>
        private static string LongKey()
        {
            Battle b = s_Battle;
            if (BattleRun() == null) return null;
            Guid g;
            SceneData scene;
            if (b.Enc != null && IsGuid(b.Enc, out g) && Singleton<TemplateManager>.Instance.CampaignScenes.TryGetValue(new ResourceId(g), out scene) && HumanSceneDeck(scene as EncounterScene)) return null;
            return "long:" + b.Merc;
        }

        /// <summary>The effects earlier battles left on the cards of the battle in progress (see DungeonLong).</summary>
        public static string LongEffects()
        {
            string key = LongKey(), v;
            return key != null && BattleRun().Vars.TryGetValue(key, out v) ? v : null;
        }

        /// <summary>The session's "endofdungeonabilities" event, at the end of a won battle (saved by OnGameEnded).</summary>
        public static void OnLongEffects(object value)
        {
            string key = LongKey(), v = DungeonLong.Encode(value);
            if (key == null || v == null) return;
            if (v == "") BattleRun().Vars.Remove(key); else BattleRun().Vars[key] = v;
            Debug.Log("[HexRevival] [Dungeons] until end of dungeon: " + (v == "" ? 0 : v.Split(';').Length) + " card(s) keep their effects");
        }

        private static void StartBattle(Run r, string room, Step s, string enc)
        {
            string evt;
            Choice(r, room, s, out evt);
            s_Battle = new Battle { Run = r, Room = room, Step = s, Reward = Resolve(r, room, ByChoice(s.OnReward, evt, s.Reward)), Success = ByChoice(s.OnSuccess, evt, s.Success), Enc = enc };
            Debug.Log("[HexRevival] [Dungeons] battle " + r.Def.Name + " " + room + " (" + Resolve(r, room, s.Enc) + ")");
            Opponents.NextSetup = BattleSetup(r);
            Campaign.LaunchBattle(r.Champ, enc, r.Def.Name + " " + room, Effects(r));
            s_Battle.Merc = Campaign.LastBattleMerc;
        }

        // ------------------------------------------------------------------
        // Dungeon-long effects
        // ------------------------------------------------------------------

        /// <summary>
        /// Boons found in a dungeon, kept "for the remainder of the dungeon" (Src.Game: the conversations' texts). They
        /// are the game's effect cards that no scene uses (set PvE_AZ2_Created_Effects), run by the battles' AI side
        /// like scene effects ("each opposing champion...").
        /// </summary>
        private static readonly Dictionary<string, string> EventEffects = new Dictionary<string, string>
        {
            { "choice_library", "Scrolls of Portsmeare" },     // "two random actions in your deck get 'Draw a card'"
            { "choice_armory", "Portsmeare Armaments" },       // "four random troops in your deck get +1/+1"
        };

        /// <summary>Rooms whose conversation grants a boon (dungeon key/room -> effect card).</summary>
        private static readonly Dictionary<string, string> RoomEffects = new Dictionary<string, string>
        {
            { "kraken/NodeH", "Discovered Lost Riches" },      // Algae Cave: "two random cards ... cost -1 each game"
            { "kukatan/NodeG", "Pocket of Lucky Coins" },      // Dead End: "begin each game with a Coins of Kismet"
            { "kukatan/NodeS", "Fist Full of Berries" },       // Buzzing Tangle: "begin each game with a Polyberry Pouch"
            // Dark Chamber: "You will begin each game with +1 charge for the remainder of the dungeon" (Src.Game). No effect
            // card gives one charge ("Energized to Defeat the Kraken" gives two): the charge is added to the player's
            // champion once the mulligan is over (BattleSetup), as the arena's modifiers. Not reproduced before 1.2.19.
            { "kraken/NodeM", "+charge" },
        };

        /// <summary>The game's own effects of the run that are not effect cards ("fx:+charge"), applied after the mulligan.</summary>
        private static Action<StandaloneSession, Player, Player> BattleSetup(Run r)
        {
            if (!r.Vars.ContainsKey("fx:+charge")) return null;
            return (ss, ai, me) => { if (me != null) ss.AddChargePoints(me.m_ChampionCard, 1, false); };
        }

        /// <summary>
        /// Effect cards for the run's next battle: its boons, and in the Great Machine Graveyard the repaired robot
        /// ("assistance subroutines", Src.Game) with the weapons installed: Robot Helper (Basic / Shield / Bopper /
        /// Cannon ... / Maxed), Mega-Bot 1000 to 8000. The robot joins every battle once it is assembled (Assembly Yard):
        /// Src.Video, KVC part 3, the Mega-Bot 1000, then 3000, 5000, 8000 card in every battle after the repair and each weapon.
        /// </summary>
        private static List<string> Effects(Run r)
        {
            List<string> res = new List<string>();
            foreach (KeyValuePair<string, string> kv in r.Vars) if (kv.Key.StartsWith("fx:") && !kv.Key.StartsWith("fx:+")) res.Add(kv.Key.Substring(3));
            string defence;
            if (r.Vars.TryGetValue("defence", out defence)) res.Add(defence);   // Fort Romor (card template id)
            if (r.Def.Key == "machinegraveyard" && Cleared(r, "NodeH"))
            {
                List<string> w = new List<string>();
                if (Cleared(r, "NodeK")) w.Add("Cannon");      // Melting Pot: Slag Cannon
                if (Cleared(r, "NodeI")) w.Add("Shield");      // Big Magnet Thing: Magnet Shield
                if (Cleared(r, "NodeJ")) w.Add("Bopper");      // the Crusher: Big Bopper
                res.Add("Robot Helper (" + (w.Count == 0 ? "Basic" : w.Count == 3 ? "Maxed" : string.Join(" + ", w.ToArray())) + ")");
            }
            return res;
        }

        /// <summary>The value given for the dialogue choice made (OnReward, OnSuccess), else the step's own.</summary>
        private static string ByChoice(Dictionary<string, string> byEvent, string evt, string own)
        {
            string v;
            return evt != null && byEvent != null && byEvent.TryGetValue(evt, out v) ? v : own;
        }

        /// <summary>Called once when a match ends. Returns false if it was not a dungeon battle.</summary>
        public static bool OnGameEnded(bool won)
        {
            Battle b = s_Battle;
            if (b == null) return false;
            s_Battle = null;
            Run r = Get(b.Run.Champ);
            if (r == null || r != b.Run) return true;
            string room = b.Room;
            QuestSim.Note("  battle " + r.Def.Name + " " + room + (won ? " won" : " lost"));
            Debug.Log("[HexRevival] [Dungeons] battle " + room + (won ? " won" : " lost"));
            r.Seen.Remove(room + ":" + Done(r, room));
            r.Vars.Remove("choice:" + room);
            // Fort Romor: a defence used in a won battle is gone (Src.Video, Vandersveldt part 69). After a lost battle
            // it stays (not seen: PLACEHOLDER).
            string defence;
            if (r.Vars.TryGetValue("defence", out defence))
            {
                r.Vars.Remove("defence");
                if (won) r.Vars["defused:" + defence] = "1";
            }
            string enc = b.Enc;
            if (won)
            {
                // The mercenary challenge room won by a party mercenary: one challenge for it (see PickMercNode), and the
                // reward's "Challenge Completed" line with its bonus gold (Progression.OnCampaignBattleWon).
                string challengeMerc = null;
                SceneData playedScene = null;
                Guid encGuid;
                if (enc != null && IsGuid(enc, out encGuid)) Singleton<TemplateManager>.Instance.CampaignScenes.TryGetValue(new ResourceId(encGuid), out playedScene);
                if (room == MercNode(r) && !string.IsNullOrEmpty(b.Merc) && !HumanSceneDeck(playedScene as EncounterScene))
                {
                    r.Vars["mercnode"] = "-";
                    Mercenaries.AddChallenge(b.Merc);
                    challengeMerc = b.Merc;
                }
                if (enc != null) Quests.SetFlag(r.Champ, "won:" + enc, "1");
                if (enc != null) Quests.OnEncounterWon(r.Champ, enc, Progression.AnyTamed());
                r.Outcome = Conv(r, room, b.Success);
                if (r.Outcome != null) r.Vars["won"] = "1";
                StepDone(r, room);
                // Bonus gold ("a small amount of bonus gold if you manage to defeat an enemy on your first attempt", game
                // hint): Src.Video (KVC) shows it from the run's second win on, until the run's first defeat.
                string w; int wins; r.Vars.TryGetValue("wins", out w); int.TryParse(w, out wins);
                r.Vars["wins"] = (wins + 1).ToString();
                r.Vars.Remove("lostat");
                if (b.Reward != null) Progression.OnCampaignBattleWon(r.Champ, b.Reward, wins > 0 && Losses(r) == 0, challengeMerc);
            }
            else
            {
                if (r.Key == "kukatan" && room == "NodeN" && LukazLaidLow()) r.Vars["lukazlow"] = "1";
                r.Outcome = Conv(r, room, b.Step.Fail);
                // A dungeon life is lost (none in Castle Crayburn); the last one ends the run.
                r.Vars["losses"] = (Losses(r) + 1).ToString();
                string at; int inRow = 0;
                if (r.Vars.TryGetValue("lostat", out at) && at.StartsWith(room + ":")) int.TryParse(at.Substring(room.Length + 1), out inRow);
                r.Vars["lostat"] = room + ":" + (inRow + 1);
                r.Lost = !r.Def.Starter && Losses(r) >= Lives(r.Champ);
                if (r.Outcome == null) ShowLives(r);
            }
            // Lost: no room in progress any more (the client shows the "dungeon lost" window once the
            // fail conversation is over; in Castle Crayburn the room can be tried again).
            r.ALoc = r.Outcome != null ? room : null;
            if (won && r.Outcome == null && AfterStep(r, room)) return true;
            Save();
            return true;
        }

        /// <summary>
        /// The battle just over had Lukaz transformed: his Behemoth left play (Lukaz's power then turns him into Lukaz, Laid
        /// Low), or his champion card already is Lukaz, Laid Low.
        /// </summary>
        private static bool LukazLaidLow()
        {
            StandaloneSession ss = Server.CurrentSession;
            if (ss == null) return false;
            try
            {
                bool behemoth = false, inPlay = false;
                foreach (Card c in ss.GetAllCards())
                {
                    string name = c != null && c.m_CardTemplate != null && c.m_CardTemplate.m_Name != null ? c.m_CardTemplate.m_Name.Trim() : null;
                    if (name == null) continue;
                    if (name.Contains("Laid Low") && (c.m_CurrentCardCollection & ECardCollections.Champions) != 0) return true;
                    if (name != "Lukaz's Behemoth") continue;
                    behemoth = true;
                    if ((c.m_CurrentCardCollection & ECardCollections.Warzone) != 0) inPlay = true;
                }
                return behemoth && !inPlay;
            }
            catch (Exception e) { Debug.LogWarning("[HexRevival] [Dungeons] Lukaz: " + e.Message); }
            return false;
        }

        /// <summary>After a lost battle: the dungeon lives left (the client does not show them).</summary>
        private static void ShowLives(Run r)
        {
            if (r.Def.Starter || r.Lost) return;
            int left = Lives(r.Champ) - Losses(r);
            QuestSim.Note("  dungeon lives left: " + left);
            if (!QuestSim.Active) Notices.Show(Loc.Get("dungeon_lives", left));
        }

        // ------------------------------------------------------------------
        // Quest simulation and test commands
        // ------------------------------------------------------------------

        /// <summary>Sim: enters a dungeon (no transition is played).</summary>
        internal static string SimEnter(ulong champ, string key)
        {
            Def d = ByKey(key) ?? Defs().Find(x => x.Name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0);
            if (d == null) return "no dungeon " + key;
            Load();
            NewRun(champ, d);
            return "entered " + d.Name + ": " + SimMap(champ);
        }

        /// <summary>Sim: the map as the client gets it.</summary>
        internal static string SimMap(ulong champ)
        {
            Run r = Get(champ);
            if (r == null) return "not in a dungeon";
            GameplayState gs = BuildState(r);
            List<string> l = new List<string>();
            foreach (Location x in gs.VisLocs)
            {
                if (!x.Visible) continue;
                l.Add(x.Node + "=" + x.Type + (x.Enabled ? "" : " (locked)") + (x.Completed ? " (done)" : "") + (x.AutoStart ? " (auto)" : "")
                    + (x.ConversationID != null ? " \"" + Campaign.ConversationName(x.ConversationID) + "\"" : "")
                    + (x.Encounter != null ? " [" + SceneName(x.Encounter) + "]" : ""));
            }
            return (gs.CurState != "EXPLORE" ? gs.CurState + " " : "") + string.Join(", ", l.ToArray());
        }

        /// <summary>Sim: plays a room: its conversations, and its battle won or lost. Returns what happened.</summary>
        internal static string SimRoom(ulong champ, string room, bool win, params string[] events)
        {
            Run r = Get(champ);
            if (r == null) return "not in a dungeon";
            StartLocation(r.CampId, room, null);
            if (r.ALoc != room) return room + ": not reachable";
            StringBuilder sb = new StringBuilder(room + ":");
            for (int guard = 0; guard < 12 && Get(champ) == r && r.ALoc == room; guard++)
            {
                GameplayState gs = BuildState(r);
                Location l = gs.VisLocs.Find(x => x.Node == room);
                if (l == null) break;
                if (gs.CurState == "LOSE") { sb.Append(" LOSE"); break; }
                if (l.Type == "Convo")
                {
                    sb.Append(" \"" + Campaign.ConversationName(l.ConversationID) + "\"");
                    if (r.Outcome == null) foreach (string e in events) SendEvent(r.CampId, e, null, null);
                    SendEvent(r.CampId, "conv_done", null, null);
                }
                else if (l.Type == "Encounter")
                {
                    sb.Append(" [" + SceneName(l.Encounter) + "]");
                    SendEvent(r.CampId, "start", null, null);
                    if (s_Battle == null) break;
                    OnGameEnded(win);
                }
                else { SendEvent(r.CampId, "empty_done", null, null); }
            }
            if (Get(champ) != r) sb.Append(" -> left the dungeon");
            return sb.ToString();
        }

        internal static void SimForfeit(ulong champ) { Run r = Get(champ); if (r != null) Forfeit(r.CampId); }

        private static string SceneName(string id)
        {
            SceneData sd;
            return Singleton<TemplateManager>.Instance.CampaignScenes.TryGetValue(new ResourceId(id), out sd) ? sd.m_Name : id;
        }

        /// <summary>
        /// "dun audit": each room of each dungeon against the game's dungeon template (Src.Game m_ItemData: map node and
        /// title) and the map prefab's nodes; each battle with its scene title. Written to HexRevivalDungeonAudit.txt.
        /// </summary>
        public static string Audit()
        {
            Index();
            TemplateManager tm = Singleton<TemplateManager>.Instance;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            ulong champ = 0;
            try { champ = GameClient.Instance.PlayerProfile.GetCurrentChampion().Id; } catch { }
            foreach (Def d in Defs())
            {
                SceneData sdata;
                DungeonTemplate dt = tm.CampaignScenes.TryGetValue(new ResourceId(d.Id), out sdata) ? sdata as DungeonTemplate : null;
                Dictionary<string, string> titles = new Dictionary<string, string>();
                if (dt != null) foreach (DungeonItemData it in dt.m_ItemData) if (!string.IsNullOrEmpty(it.m_MapNodeId)) titles[it.m_MapNodeId] = (titles.ContainsKey(it.m_MapNodeId) ? titles[it.m_MapNodeId] + " + " : "") + it.m_Name;
                HashSet<string> prefab = new HashSet<string>(Edges(d).Keys);
                sb.Append("== ").Append(d.Name).Append(dt == null ? " (no template)" : "").Append(" prefab nodes: ").Append(string.Join(",", new List<string>(prefab).ToArray())).Append('\n');
                try
                {
                    GameObject pf = Resources.Load(d.NodesPrefab) as GameObject;
                    if (pf != null)
                        foreach (Transform t in pf.GetComponentsInChildren<Transform>(true))
                            if (t.GetComponent<UIDungeonMapNodeData>() != null) sb.Append("   pos ").Append(t.name).Append(' ').Append(t.localPosition).Append('\n');
                }
                catch { }
                // What the location window shows for each map node (title, text, picture), after the mod's aliases.
                if (dt != null)
                {
                    Dictionary<string, DungeonItemData> items = new Dictionary<string, DungeonItemData>();
                    foreach (DungeonItemData it in dt.m_ItemData) if (!string.IsNullOrEmpty(it.m_MapNodeId)) items[it.m_MapNodeId] = it;
                    Campaign.FactionItemData(items);
                    GameObject pf2 = Resources.Load(d.NodesPrefab) as GameObject;
                    if (pf2 != null)
                        foreach (UIDungeonMapNodeData nd in pf2.GetComponentsInChildren<UIDungeonMapNodeData>(true))
                        {
                            if (nd.IsPathFork) continue;
                            DungeonItemData it;
                            if (!items.TryGetValue(nd.name, out it)) { sb.Append("   window ").Append(nd.name).Append(": EMPTY (no item data)").Append(d.Rooms.ContainsKey(nd.name) ? " MOD ROOM" : "").Append('\n'); continue; }
                            sb.Append("   window ").Append(nd.name).Append(": '").Append(it.Title).Append("' texts=").Append(it.Descriptions != null ? it.Descriptions.Count : 0)
                              .Append(" picture=").Append(string.IsNullOrEmpty(it.m_NodeScapeArtNumber) ? "-" : it.m_NodeScapeArtNumber).Append('\n');
                        }
                }
                foreach (string t in titles.Keys) if (!d.Rooms.ContainsKey(t)) sb.Append("   template node not in the mod: ").Append(t).Append(" ").Append(titles[t]).Append('\n');
                Run r = new Run { Champ = champ, Key = d.Key };
                foreach (Room room in d.Rooms.Values)
                {
                    string title;
                    titles.TryGetValue(room.Id, out title);
                    sb.Append("   ").Append(room.Id).Append(prefab.Contains(room.Id) ? "" : " (NOT IN PREFAB)").Append(" | template: ").Append(title ?? "-");
                    foreach (Step st in room.Steps)
                    {
                        if (st.Enc == null) continue;
                        string id = Enc(r, room.Id, st.Enc);
                        SceneData sc;
                        string scene = id != null && tm.CampaignScenes.TryGetValue(new ResourceId(id), out sc) ? sc.m_Name + " [" + ((sc as EncounterScene) != null ? ((EncounterScene)sc).m_Title : "") + "]" : "? " + st.Enc;
                        sb.Append(" | battle: ").Append(scene);
                    }
                    sb.Append('\n');
                }
            }
            File.WriteAllText(Path.Combine(LocalServer.Root, "HexRevivalDungeonAudit.txt"), sb.ToString());
            return "written HexRevivalDungeonAudit.txt";
        }

        /// <summary>"dun check": every name of every dungeon, for every race (missing ones listed).</summary>
        public static string Check()
        {
            s_DevAllNames = true;
            try { return CheckNames(); } finally { s_DevAllNames = false; }
        }

        private static string CheckNames()
        {
            Index();
            List<string> missing = new List<string>();
            int count = 0;
            foreach (Def d in Defs())
            {
                if (Edges(d).Count == 0) missing.Add(d.Name + ": map prefab " + d.NodesPrefab);
                foreach (Room room in d.Rooms.Values)
                    if (!Edges(d).ContainsKey(room.Id)) missing.Add(d.Name + ": room " + room.Id + " not on the map");
                foreach (ERace race in new[] { ERace.Human, ERace.Elf, ERace.Coyotle, ERace.Orc, ERace.Dwarf, ERace.ShinHare, ERace.Vennen, ERace.Necrotic })
                {
                    Run r = new Run { Champ = 0, Key = d.Key };
                    foreach (Room room in d.Rooms.Values)
                        for (int i = 0; i < room.Steps.Count; i++)
                        {
                            Step s = room.Steps[i];
                            foreach (string form in d.Key == "tranquildream" ? Forms : new[] { "" })
                            foreach (string cr in d.Key == "tranquildream" && Array.IndexOf(DreamRooms, room.Id) >= 0 ? Creatures : new[] { "Turtle" })
                            foreach (string ally in d.Key == "brutecrown" || d.Key == "machinegraveyard" ? Gnolls : new string[] { null })
                            {
                                r.Vars["form"] = form;
                                r.Vars["c:" + room.Id] = cr;
                                if (ally != null) r.Vars["ally"] = ally;
                                List<string[]> names = new List<string[]> { new[] { "conv", s.Conv }, new[] { "enc", s.Enc }, new[] { "success", s.Success }, new[] { "fail", s.Fail } };
                                if (s.On != null) foreach (string o in s.On.Values) if (o != null && o != Skip && o != Stay) names.Add(new[] { "enc", o });
                                if (s.OnSuccess != null) foreach (string o in s.OnSuccess.Values) names.Add(new[] { "success", o });
                                foreach (string[] kv in names)
                                {
                                    if (kv[1] == null || kv[1].Length == 36) continue;
                                    foreach (string branch in Branches(kv[1]))
                                    {
                                        string name = ResolveFor(r, room.Id, branch, race);
                                        count++;
                                        foreach (string variant in Variants(name))
                                            if ((kv[0] == "enc" ? Lookup(s_Encs, variant, false) : Lookup(s_Convs, variant, true)) == null)
                                            {
                                                string m = d.Name + " " + room.Id + " " + kv[0] + ": " + variant;
                                                if (!missing.Contains(m)) missing.Add(m);
                                            }
                                    }
                                }
                            }
                        }
                }
            }
            return count + " names checked, " + missing.Count + " missing" + (missing.Count > 0 ? ":\n  " + string.Join("\n  ", missing.ToArray()) : "");
        }

        /// <summary>The name with the race given (champion-independent), and the Usurper's three Shepherd's Rest variants.</summary>
        private static string ResolveFor(Run r, string node, string s, ERace race)
        {
            s = s.Replace("{R}", race == ERace.ShinHare ? "Shin'hare" : race.ToString());
            s = s.Replace("{F}", race.GetFaction() == EFactions.Underworld ? "Underworld" : "Ardent");
            return Resolve(r, node, s);
        }

        /// <summary>The name with each way its {?X:yes:no} tokens can go.</summary>
        private static List<string> Branches(string s)
        {
            Match m = CondToken.Match(s);
            if (!m.Success) return new List<string> { s };
            List<string> res = new List<string>();
            foreach (int g in new[] { 2, 3 })
                res.AddRange(Branches(s.Substring(0, m.Index) + m.Groups[g].Value + s.Substring(m.Index + m.Length)));
            return res;
        }

        private static IEnumerable<string> Variants(string name)
        {
            yield return name;
            foreach (string d in new[] { "Medium", "Hard" }) if (name.EndsWith(" Easy")) yield return name.Substring(0, name.Length - 4) + d;
            if (name.StartsWith("Usurper Shepherd's Rest")) { yield return "Usurper Shepherd's Rest Both Dead"; yield return "Usurper Shepherd's Rest Ghuuhg Dead"; }
        }

        /// <summary>"dun ..." test commands (current champion).</summary>
        public static string Command(string[] parts)
        {
            string sub = parts.Length > 1 ? parts[1] : "";
            if (sub == "check") return Check();
            if (sub == "audit") return Audit();
            if (sub == "mercrooms")
            {
                // dev: "dun mercrooms" = the battle rooms left out of the mercenary challenge (played with the scene's deck)
                StringBuilder sb = new StringBuilder();
                foreach (Def d in Defs())
                    foreach (Room room in d.Rooms.Values)
                        if (room.Steps.Exists(st => st.Enc != null && SceneDeckFor(st.Enc))) sb.Append(d.Key).Append('/').Append(room.Id).Append(room.Final ? " (final)" : "").Append('\n');
                return sb.Length > 0 ? sb.ToString() : "none";
            }
            if (sub == "stale" && parts.Length > 2)
            {
                // dev: "dun stale <champion id>" = opens that champion's dungeon id as the client does with an id it still
                // holds (back from a battle, a queued transition): see GetSummary / QueryState
                ulong sid;
                if (!ulong.TryParse(parts[2], out sid)) return "dun stale <champion id>";
                UICampaignZoneVMBase.StateContext sctx = new UICampaignZoneVMBase.StateContext();
                sctx.CampaignId = DunBase + sid;
                sctx.CampaignType = CampaignType.DUNGEON;
                UICampaignZoneVMBase.TransitionToState(CampaignType.DUNGEON, sctx);
                return "opening " + sctx.CampaignId + (InRun(sid) ? " (run in progress)" : " (no run)");
            }
            if (sub == "go")
            {
                // dev: "dun go <champion id>" = play that champion, as the champion select screen does
                PlayerProfile pp = GameClient.Instance.PlayerProfile;
                ulong id;
                PlayerChampion pc = parts.Length > 2 && ulong.TryParse(parts[2], out id) ? pp.GetPvEChampionById(id) : null;
                if (pc == null)
                {
                    List<string> l = new List<string>();
                    foreach (PlayerChampion c in pp.Champions) if (!c.IsSubChampion) l.Add(c.Id + " " + c.Name + " " + c.Race);
                    return "champions: " + string.Join(", ", l.ToArray());
                }
                pp.SetCurrentChampion(pc);
                ClientCampaignManager.QueryCurrentCampaign(pc.Id, gs =>
                {
                    UICampaignZoneVMBase.StateContext ctx = new UICampaignZoneVMBase.StateContext();
                    ctx.CampaignId = gs.CampID;
                    ctx.CampaignType = gs.GetCampaignType();
                    UICampaignZoneVMBase.TransitionToState(ctx.CampaignType, ctx);
                });
                return "playing " + pc.Name;
            }
            if (sub == "nodes")
            {
                // dev: "dun nodes" = the open map's nodes: shown, enabled, done, screen position, and their paths (* = drawn)
                UIDungeonZoneViewModel vm = UnityEngine.Object.FindObjectOfType<UIDungeonZoneViewModel>();
                if (vm == null) return "no map open";
                BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                Dictionary<string, UIDungeonMapNode> nodes = typeof(UIDungeonZoneViewModel).GetField("m_UIDungeonMapNodes", bf).GetValue(vm) as Dictionary<string, UIDungeonMapNode>;
                StringBuilder sb = new StringBuilder();
                Camera cam = Camera.main;
                foreach (UIDungeonMapNode n in nodes.Values)
                {
                    Vector3 sp = cam != null ? cam.WorldToScreenPoint(n.transform.position) : n.transform.position;
                    sb.Append(n.name).Append(n.IsVisible ? " shown" : " hidden").Append(n.LocationEnabled ? "" : " disabled").Append(n.Completed ? " done" : "")
                      .Append(" @").Append((int)sp.x).Append(',').Append((int)sp.y).Append(" ->");
                    foreach (KeyValuePair<UIDungeonMapNode, UIDungeonMapNode.NodeConnection> c in n.Connections)
                        sb.Append(' ').Append(c.Key.name).Append(c.Value.Path != null && c.Value.Path.gameObject.activeInHierarchy ? "*" : "");
                    sb.Append('\n');
                }
                return sb.ToString();
            }
            if (sub == "click")
            {
                // dev: "dun click <node>" = click a node of the open map (dungeon or AZ1): walks there, or starts it if the token is on it
                UIDungeonZoneViewModel vm = UnityEngine.Object.FindObjectOfType<UIDungeonZoneViewModel>();
                if (vm == null) return "no map open";
                BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                Dictionary<string, UIDungeonMapNode> nodes = typeof(UIDungeonZoneViewModel).GetField("m_UIDungeonMapNodes", bf).GetValue(vm) as Dictionary<string, UIDungeonMapNode>;
                UIDungeonMapNode node;
                if (parts.Length < 3 || nodes == null || !nodes.TryGetValue(parts[2], out node)) return "nodes: " + (nodes != null ? string.Join(", ", new List<string>(nodes.Keys).ToArray()) : "none");
                if (vm.CurrentLocation == node) typeof(UIDungeonZoneViewModel).GetMethod("AttemptStartCurrentMapNode", bf).Invoke(vm, null);
                else typeof(UIDungeonZoneViewModel).GetMethod("AttemptMoveToNode", bf).Invoke(vm, new object[] { node, false });
                return (vm.CurrentLocation == node ? "start " : "move to ") + node.name + " (" + node.LocationType + (node.Completed ? ", done" : "") + (node.LocationEnabled ? "" : ", disabled") + ")";
            }
            ulong champ = GameClient.Instance.PlayerProfile.GetCurrentChampion().Id;
            switch (sub)
            {
                case "enter":
                    // dev: "dun enter tranquildream" = enter that dungeon now (from the AZ1 map)
                    if (parts.Length < 3 || ByKey(parts[2]) == null) return "dungeons: " + string.Join(", ", Defs().ConvertAll(d => d.Key).ToArray());
                    Enter(champ, parts[2]);
                    return "entering " + parts[2];
                case "map": return SimMap(champ);
                case "leave":
                {
                    Run r = Get(champ);
                    if (r == null) return "not in a dungeon";
                    Leave(r, "dev");
                    return "left";
                }
                case "clear":
                {
                    // dev: "dun clear NodeB" = the room's steps are done (its neighbours revealed)
                    Run r = Get(champ);
                    Room room = r != null && parts.Length > 2 ? RoomOf(r, parts[2]) : null;
                    if (room == null) return "no such room";
                    while (Done(r, room.Id) < room.Steps.Count) StepDone(r, room.Id);
                    r.ALoc = null; r.Outcome = null;
                    Save();
                    if (room.Final) { Finish(r); return "finished"; }
                    return SimMap(champ);
                }
                case "skipcrayburn":
                {
                    // Castle Crayburn skipped: straight to the AZ1 map (no quest reward).
                    Run r = Get(champ);
                    if (r == null || r.Key != "crayburn") return "not in Castle Crayburn";
                    Quests.SetFlag(champ, "dungeon:" + CrayburnId, "skipped");
                    Leave(r, "skipped");
                    return "skipped";
                }
            }
            return "dun check | go <champion> | stale <champion> | enter <key> | map | clear <room> | leave | skipcrayburn";
        }
    }
}
