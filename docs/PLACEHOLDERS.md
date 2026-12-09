# Placeholder register (updated 2026-11-05: review of what is missing, 1.2.19)

Every value or behaviour in the mod that is not backed by a source is tagged `PLACEHOLDER` in the code
(or `Source = Src.Placeholder` in the reward tables). This file lists them so that, when a new source turns
up, it is clear what to check. Regenerate the full table with:
`grep -n "PLACEHOLDER\|Src.Placeholder" mods/HexRevival/src/HexRevival/*.cs`

Rule (from 1.2.6): no guess without the tag. A guess that the existing videos could settle is not a
placeholder, it is unfinished work: check the videos first (they are in campaign order, see
claude/campaign-chronology-and-dungeons.md), and use a placeholder only for what no video shows.

## The Ruin of Ripplewood with Pandemonium Perforators (2026-12-02)

| What | Was | Now | Source / why |
|---|---|---|---|
| The Ruin of Ripplewood's Perforators versions (alone, and with Breached Socks) | opposing cards with cost exactly X go back to hand (the card data) | opposing cards with cost X **or less**, in effect and in the card's text, as the item's description says | The game's item text disagrees with its card data; ZymmerOP asked for the item's version. Which one the original server played is unknown (CardFixes.cs) |

## Alachian Sea pack commons, champion levels 16–20 (2026-11-24)

| What | Was | Now | Source / why |
|---|---|---|---|
| Champion levels 16–20 (account option "Champion levels up to 20", off by default) | none (cap 15) | 20,000 XP per level after 15 | PLACEHOLDER: TalekithOP's suggestion; the original never went past 15 |
| Sets of the 2 commons of an AZ2 pack (Alachian Sea Pack and its dungeons' packs) | sets 1–3, as the AZ1 packs | sets 5–9 (Herofall, Scars of War, Frostheart, Dead of Winter, Doombringer) | PLACEHOLDER: TalekithOP's suggestion, so that the later sets' commons can be found; no source for the real packs |

## Mercenary challenge gold and Battlegrounds account XP (2026-11-21, 1.2.39)

| What | Was | Now | Source / why |
|---|---|---|---|
| Dungeon "Challenge Completed" line | missing, its condition unknown | the mercenary challenge room won by a party mercenary: the line with the mercenary's portrait and a second gold line of 100% of the battle's gold | settled: Game (Loc MERC_NODE_COMPLETED is "Challenge Completed"; hint Hint_Mercenary_ChallengeNode: bonus gold for a mercenary's win), Video (+100%); Talekith |
| Account XP for a Battlegrounds win (gauntlets, ladder) | none | 50, as a PvE win | PLACEHOLDER: ZymmerOP remembered Battlegrounds giving account XP; the amount is his suggestion |

## Booster alternate arts (2026-11-19)
Epic cards are alternate art versions, which the game shows with their base card's rarity. Until 1.2.34 the top card
was an epic 1 time in 5 (when not legendary), so an alternate art common or uncommon could take the rare's place
(Talekith, Zymmer). Now (user 2026-11-19) the yield is the same, but the alternate art replaces a card of its own
shown rarity (a common slot, an uncommon slot, or the top slot for a rare or legendary one). PLACEHOLDER: the yield
(1 booster in 5 when the top card is not legendary, about 1 in 6 overall), one per booster, which slot.
Fused cards (Doombringer's Ender and Terminus pairs) no longer come at random: the original made them only by fusion.

## Review of what is missing (2026-11-05, 1.2.19)
The user asked for everything still missing to be done, "even if we're not 100% sure": each guess below is tagged
PLACEHOLDER in the code, with the reasoning next to it.

| What | Was | Now | Source / why |
|---|---|---|---|
| Sapphire Gate (Node073) | always open | locked ("Step 1 - Locked") until The Blood Beneath is accepted | PLACEHOLDER, inferred: the gate guards the dead end that leads to that quest's goal (Game map: The Scar - Sapphire Gate - Valley of Sighs - Dusk Hollow - Eagle Mesa - Skittering Ridge); Gurtok: "I'll show you how to get there" (Game); every run had the quest when it opened the gate (MHS UW 2017-01-18, MHS Ardent 2017-03-28, Vandersveldt 63). No video shows the key given (MHS Ardent 2017-02-07 [wx5ts5GbQUE] 16:01-16:41: Gurtok's quest start, no item window). Ruled out: The Three Braves (hex-server's trigger: Vandersveldt opens the gate in part 63, gets the regulator in 64 and turns the quest in in 65; the sapphire conduit is installed in the robot); the other "sapphire" conversations (Crayburn's fallen sapphire, taming hints, AZ2/AZ3 content). Also fits: Gnomes Come Home (finished before every visit) |
| Mercenary leveling | not reproduced | the client's mercenary sheet works: 2 challenges + 25,000 gold per level, the upgraded template plays and gives its passive | Game (the client's sheet, MercLeveling, "mercupd", default 2 challenges); a 2016 Steam thread (2 challenges, 25,000 gold). PLACEHOLDER: the same cost for every level |
| Mercenary challenge room ("/merc_node_ch") | none | one battle room of each dungeon run, drawn at random (not the final one, none in Castle Crayburn); a win there by a party mercenary is one challenge for it | Game: the client marks the room (UIDungeonMapNode.IsMercNode); which room and the rule: PLACEHOLDER (no video shows the marker) |
| Kraken Dark Chamber | not reproduced | +1 charge for the player's champion in every later battle of the run | Game: "You will begin each game with +1 charge for the remainder of the dungeon" |
| Arena: The Primal of Luck, Infernal Professor | not done | your champion plays Kismet's Reverie / each champion plays Infernal Professor, for no cost, after the mulligan | Game: ArenaPVE_Challenge_Body6 / 9 (when they are played: PLACEHOLDER) |
| Arena: "Arena Challenge - Runic", "Arena Challenge - Banners" | not used | two more challenges: the opponent plays Runic ("Actions in all zones get Runic"), each champion plays Banners (a random banner) | Game: AI Only Cards with no text or conversation; who plays them: PLACEHOLDER |
| Account level stardust | 300 gold | one Rare Stardust | the mod has stardust since 1.2.14; which and how much: PLACEHOLDER |
| Account level alternate arts | nothing | an alternate art card of the current set at level 22 | Src.Wiki2019 ("common alternate arts" in levels 22-26); which card and level: PLACEHOLDER |

Still not done, and why: Swarm! Swarm!, Rage and Charge! (arena: they change every card's values, no card of the game
data does it); Pappy Jasper's Whip; Mayor Galway's death; the Kraken's sea hag curses and tentacles (in-battle scenes); the Crayburn
watchtower's training battle (no encounter in the game data); Hogarth's challenge window (console only); Swiss and
single elimination tournaments; the Wheel of Fate items, event and Kickstarter items with no source of how they were
won; Horwich Sea's "Princess Revert" (no run shows it); the never-released content listed below.

## Settled from the Water Elemental videos (2026-11-04, Src.Video)
A Necrotic champion's let's play, "Chronicles of Entrath" parts 1-26 (Feb 2016 - Mar 2017: Crayburn to Brutecrown Bluff),
plus Frost Ring Arena runs of 2015. Most rewards agree with the other runs; what it changed:

| What | Was | Now | Source |
|---|---|---|---|
| Campaign pack non-card slots | 1 equipment + (equipment, or stardust 1 time in 3) | 2 slots, each an equipment or a stardust 13.5% of the time | the store's pack text (part 20 0:40) + 48 packs (13 stardust in 96 slots, twice both) |
| Stardust weights in packs | Common 35, Uncommon 35, Rare 25, Legendary 5 (PLACEHOLDER) | 5 / 3 / 6 / 1, the 15 seen (small sample) | Vandersveldt, Water Elemental, MHS |
| Howling Plains pack in the store | additional item, 300 gold (PLACEHOLDER) | "Adventure Pack 1", 1,000 gold; every campaign pack now sold on progression accounts, the others at 1,150-2,350 in the same proportions (PLACEHOLDER), or 300-700 with the "Cheaper campaign packs" option (user 2026-11-04) | part 20 0:25-0:52 (Nov 2016) |
| Bloated Zombie (Node021) | Conflagration Staff | a random equipment | three runs, three pieces (part 19 31:26: Commander's Brooch) |
| Smoldering Dead quest pack | Howling Plains pack | Smoldering Dead Pack | part 23 1:59 |
| Lurking Crocodile's card (AZ2 Node001) | Phoenix Guard Tactician for every champion | the champion's race card (PLACEHOLDER for Coyotle, Orc, Dwarf, Shin'hare, Vennen: inferred, the "AZ2 Encounters" rare troop of their race) | part 25 [MLVuON_wMH8] 14:39 Necrotic: Voice of Tombs; MHS UW 2017-03-02 Voice of Tombs; MHS Ardent 2017-06-19 Elf: Festival Barker; KVC part 1: Phoenix Guard Tactician (Human) |

Seen, not used: the store pack's "Bonus chance!" (one bonus: a card, Uzume's Handmaiden); a "Convocation 2016" event
item after a Fort Romor battle (Aug 2016, opened into Psilocybin Slippers); dungeon quest gold missing on the Necrotic
runs from Oct 2016 to early Mar 2017 (Smoldering Dead, Devonshire Keep here; Tranquil Dream, Fort Romor, Devonshire Keep
for MHS UW) but given in 2016 (Tranquil Dream 500, Fort Romor 1000) and to the Elf in 2017 (the mod keeps the 2017
values); Frost Ring Arena 2015: 6 wins, no loss, withdrew with 6 gold pouches (900 gold) and 2 chests after tier 1's
boss (one gave Vial of Fecundity, an arena equipment) — an older arena, its gold not used.
Not settled by these videos: Sapphire Gate key (see the 2026-11-05 review), Sister Midnight's Cunning/Instinct (2016 client, no form shown),
Fort Romor defence after a loss (part 17 wins all three lords), Brutecrown allies' order (part 26 chose Zagg again:
Vargar then Burgg at the Crumbling Gates, as KVC).

## Settled from Zymmer's notes (2026-10-29, Src.Zymmer)
"Zymmer's notes" list where every card, equipment and mercenary was obtained (`data/zymmer_sources.tsv`, generated by
`tools/gen_zymmer.py`). They name the items of each source, not the odds: the pools below are sourced, the weights
and counts drawn from them stay PLACEHOLDER.

| What | Was | Now |
|---|---|---|
| AZ2 pack contents (Alachian Sea, Brutecrown Bluff, Great Machine Graveyard, Kraken's Cove, Ruins of Kukatan) | any card / equipment of the game's AZ2 set | each pack's own list (Loot.cs) |
| Fort Romor, Devonshire Keep, The Usurper pack equipment | none of the dungeon's own pieces (missing from the 2016 sheet) | the dungeon's 9 pieces added (Loot.cs; Video agrees for Fort Romor) |
| G24A-19, Sister of the Herd, Clatterclank | not obtainable (G24A-19, Clatterclank) | Alachian Sea / Great Machine Graveyard packs, 1 in 100 (Loot.cs) |
| Sekki, Jusicus Elderberry, Vlastislav the Deathless, Tealwing | not obtainable | the store's four Kismet's Reserve packs (Store.cs, Zymmer.cs) |
| Frost Ring Arena chest cards and equipment | the arena card set (with Wheel, event and Kickstarter cards) / items noted "Arena" | the 67 cards and 436 equipment of "Frost Ring Arena Rewards" (Arena.cs) |
| Account level chests | 500 / 1,000 gold | a chest of the current set from its "Chest Loot" list (Progression.cs, Zymmer.cs) |
| Siege Pack equipment | "not named, not given" | 5 pieces (PrizePacks.cs) |

Checked and unchanged: AZ1 race quest rewards, Crayburn Castle packs, AZ1 pack cards, set chest / Wheel mercenaries.
Not used yet (no system in the mod): the Wheel of Fate items of each set, the event and Kickstarter items.

## Campaign: settled from the videos in 1.2.6 (source in the code comment next to each)
Video references: MHS = MyHotStream (UW = Underworld run, Ardent run), date + [YouTube id] + time; KVC part N + time;
Vandersveldt part N + time. Dialogue lines come from the dialogue pass (`_tools/dialogs.py`, results in
`<source>/_index/<video>.dlg.tsv` and `_handoff/campagne/dialogs_all.tsv`).

| Decision | Was | Now | Source |
|---|---|---|---|
| Devonshire Keep E, F, G, H1, H2, I, J rewards | between neighbours | 200/200, 400/250, 250/250, 500/300, 500/300, 400/300, 450/350 | reward windows, MHS UW + Ardent (Progression.cs) |
| Tranquil Dream 1st fight | 125/125 | 75 gold / 100 XP | Vandersveldt part 20 10:39 |
| Usurper quest (Sagebrush) | 900 XP + pack | 375 gold, 1000 XP, The Usurper pack | MHS Ardent 2017-03-22 [QPx3__eedOE] 13:20 |
| Brink Ridge zombie blockade scene | 19B (forest board) | 19B1 (castle board) | MHS Ardent 2017-05-16 [FoOAf3QKgC4] board |
| Scylla / Charybdis | always a battle, either line | "Pre-" line, no battle, until a sea quest is done | KVC part 14 6:36-45:55; MHS Ardent 2017-10-31; MHS UW 2017-08-18/24 |
| Bleakwind Highlands | (1.2.6 draft: post-Kraken text after the Kraken) | always the corpses text | MHS UW 2017-08-16 [H_u0T4fd7eE] 0:25, after the Kraken |
| Sea Witch opening | either | "Hag", Daphne in Distress | Vandersveldt 18-30, MHS Ardent 2017-02-07 |
| Burk Heart / Eagle Mesa faction battles | dialogue + reward | battle by faction | MHS Ardent/UW, Vandersveldt 37 |
| Gnomes Come Home | static battles | picker, routes with gnomes | MHS UW 2016-10-30 [kuNNfgNZiN4] 2:20-7:25; Vandersveldt 41-54 |
| Mithral River / raiders pairing | placeholder | confirmed | MHS Ardent 2018-03-02, 2017-08-22; MHS UW 2017-04-07 |
| Kraken mayor | placeholder "lives" | lives (both runs) | MHS UW 2017-05-25 10:32; MHS Ardent 2017-09-11 9:15 |
| Kukatan Tomb of Lingerers | placeholder | Underworld F 01 (coyotle), Ardent F 02 | KVC part 9 39:35/43:53, part 4 45:46 |
| Kukatan Blind Hollow | placeholder | dialogue only | KVC part 4 48:51, part 9 48:58 |
| Brutecrown H-1/2/3 | placeholder | Vargar / Burgg / Zagg | Src.Game: AI decks D / B / C |
| Gaal fortune duration | placeholder | next battle | MHS UW 2017-01-25 [W__kpqC147U] 0:51 |
| Graveyard robot in battle | placeholder | every battle once assembled | KVC part 3 (Mega-Bot card in every battle after the repair) |

Inferred from the game data only (no video shows them; check if a source turns up): White Hawk Step 2 after the
Killipede, AZ2 Milosh repeat dialogues, AZ2 map quest givers (Brutecrown Delta turn-in).

## Settled from the players' surveys (2026-11-02, Src.Survey2015 / Src.Survey2014, as tabulated by Src.HexServer)
The hex-server project (MTGQuarters/hex-server, branch pve-equipment-and-mercenaries, 2026-10-01) put the two
players' surveys the mod already cites into tables; their totals match the survey counts the mod uses for the Wheel's
outcomes. Numbers only, no code (AGPL).

| What | Was | Now |
|---|---|---|
| What a chest holds | 1 item; a mercenary 5% (rare or better chests), a PvE card 15%, otherwise equipment 70/30 of the chest's rarity | per chest rarity, per mille: equipment by rarity, stardust, alternate art, PvE card, mercenary, sleeve, booster (Survey2015; Zymmer.ChestTable, see PROGRESSION.md) |
| Chest sleeves | 5% of any chest | only primal chests, 102 per mille of their items (Survey2015) |
| Chest alternate arts | none | an alternate art (epic) card: the survey's lists for Sets 1-2, any of the set for the others (PLACEHOLDER) |
| Which Wheel of Fate mercenary / equipment / PvE card | any, evenly | common / uncommon / rare version: 59/5/2, 10/8/60, 64/9/5 (Survey2014) |
| Wheel's alternate art outcome | a rare of the set | an alternate art of the set (Game: the payout table; which one PLACEHOLDER) |

Still PLACEHOLDER there: how many items a legendary (2) and a primal (3) chest hold; the survey covers Sets 1-3 only.

## Settled in 1.2.10 (2026-10-30)
| What | Was | Now | Source |
|---|---|---|---|
| Booster contents | 13 commons, 3 uncommons, 1 top card | 12 commons, 4 uncommons, 1 rare or legendary, 1 treasure chest | the client's store text (BoosterPack_Content_Combined) |
| Primal pack | 2 legendaries + 13 rares, no chest | the same + 1 legendary chest | the client's text (PrimalPack_Contents) |
| Store booster mercenary | 2% per booster (PLACEHOLDER) | none: set mercenaries come from chests and the wheel | the mercenaries' item descriptions ("<set> Chest", "<set> WOF") |
| Wheel of Fate outcomes | no wheel | payout table and spin costs from the client; outcome frequencies per chest rarity from the players' 2014 survey (2,167 spins) | client texts and ChestUtils; survey sheet 1CAfwv-xqUZN-pJXx4r7Kpbz0PCtcmOFuzh0eSFAQ6Gw |
| Booster chest rarity | no chest | common | players' 2015 chest survey (93 of 93 common) |
| Hometown sparring reward | no hometown | 50 gold, 100 XP | Amaz, Let's Play part 2 9:15 |

## Unified gems, dismissing mercenaries (2026-11-30)

| What | Was | Now | Source / why |
|---|---|---|---|
| Unified gems (account option "Crafting: one gem per color, no rarity", off by default) | one gem per card copy, of its rarity | 1 / 10 / 100 / 1,000 gems of its color by rarity; crafting a card 2 / 20 / 200 / 2,000 | PLACEHOLDER: Talekith's proposal; the original had no crafting |
| Dismissing a mercenary (its sheet's "Dismiss" button) | not possible | 1,000 gold × its rarity (Common 1 … Legendary 4) | PLACEHOLDER: Talekith's proposal; the original had no way to get rid of a mercenary |

## Core commons in boosters (2026-12-09)

| What | Was | Now | Source / why |
|---|---|---|---|
| Commons of Frostheart and Doombringer boosters | the set's own commons only | the set's commons and its core commons set ("Frostheart Core Commons", "DoombringerCoreCommons", same set number), one pool, each card as likely | Talekith: no core common ever came out of a pack. The game files make them sets of their own with no booster; how many a real pack held is unknown (Progression.BoosterCommons) |

## Checked against Hex Codex and the HEX wiki (2026-10-30)
Two new sources: Hex Codex (hex-codex.romosjr.workers.dev, Src.HexCodex: a tournament database of 46,674 decks, and an
arena page quoting the game's own texts) and the HEX fandom wiki (hextcg.fandom.com, Src.Wiki: 1,227 pages, mostly
2014-2015). Every placeholder was checked against both; they give rules and item lists, never odds or gold amounts.

| What | Was | Now | Source |
|---|---|---|---|
| Opponents of the ladder, constructed gauntlet, Siege defenses and attackers | the game's prebuilt decks | prebuilt decks in the low tiers, 111 decks players brought to tournaments (2018-2020) above, with AI modifiers at the top (which decks where and the modifiers stay PLACEHOLDER, user's choice) | HexCodex (AiConfig.cs, TournamentDecks.cs) |
| Arena opponents' equipment | none | 2 / 3 / 4 pieces in tiers 2 / 3 / 4, modifying cards of their deck (which pieces PLACEHOLDER) | HexCodex arena page (Arena.cs) |
| Arena Resource buff | a permanent resource | 1 temporary and 1 permanent resource | HexCodex arena page (Arena.cs, Opponents.cs) |
| Siege attack | any deck | a Standard legal deck | HexCodex Siege rules (Siege.cs) |
| Wheel of Fate sleeves outcome | a rare of the set | one of the set's Wheel of Fate sleeves | HexCodex sleeve list (Packs.cs, Sleeves.cs) |
| Deck sleeves | only the arena's, the Siege Pack's and a few campaign ones | 425 sleeves with how each was obtained; chests, boosters, collector decks, Kismet's Reserve packs, account levels, ladder seasons, draft and gauntlet wins, holidays (chances, dates, seasons PLACEHOLDER) | HexCodex sleeve list (Sleeves.cs) |
| Dueling Pit | absent (a console screen) | its 5 prebuilt decks against the AI, from the main menu (the AI's deck PLACEHOLDER) | HexCodex, Game (DuelingPit.cs) |
| Wheel of Fate: upgrading a legendary chest | stays legendary | becomes a primal chest, "the only way to get a primal chest" | Wiki "Treasure Chest" (Packs.cs) |
| Arena: a tier won without a loss | a chest only | also takes off a loss mark ("Remove strikes by Perfecting a Tier") | HexCodex arena page (Arena.cs) |
| Arena challenges | the 4 seen on video | + Inferno, The Pacts, Shards Aplenty and The Ol' Switcheroo, from Hogarth's 10 challenges in the game's texts | Game, ArenaPVE_Challenge_Header/Body (Arena.cs) |
| Spin costs 1,200 / 3,100 / 8,500 / 30,000 / primal 0 | Game | confirmed | Wiki "Wheels of Fate" |

Conflicts kept as they are: the wiki's booster chests "of a random rarity" (the 2015 survey's 93 chests were all
common); the wiki's 2014 wheel (3 gold reels = 5,000 gold, the same odds for every chest rarity) against the later
client's payout table and the 2014 survey's counts; the wiki's "primal packs are not sold in the store" (the mod sells
them for gold); Cerebral Fulmination "each champion" in the game's challenge text, the opponent only on video.

Found, not done: the arena challenges that change every card's values (Swarm! Swarm!, Rage, Charge!: the engine
only allows that through its own effects) or play an action for free (The Primal of Luck, Infernal Professor);
Hogarth's challenge window (the client's is the consoles', without buttons on PC).

## Campaign placeholders still open
| Where | Placeholder | Why it stays |
|---|---|---|
| NodeScripts.cs (Node073) | Sapphire Gate locked until The Blood Beneath is accepted (1.2.19) | inferred from the map and Gurtok's line, see the review above; no video shows the key given |
| CampaignBoat.cs SeaMonstersAwake | wake chance 1 in 3 per voyage | the trigger was server-side: the quest tracker shows MHS Ardent attacked with no sea quest done after calm 3rd and 5th voyages, and KVC still calm after a quest turn-in; only the chance is a guess (2026-10-31) |
| Progression.cs usurper/NodeE | Finanif reward | Shepherd's Rest never fought (MHS Ardent, KVC skip it) |
| Progression.cs kukatan/NodeQ | Tomb of Omens reward | never visited on video (checked 2026-10-31: KVC parts 4, 9, 15 and MHS's 2019 Kukatan run go from the Mausoleum to the Black Hall and the Forgotten Crypt) |
| Dungeons.cs kukatan/NodeN | after a battle lost once Lukaz was laid low (his Behemoth gone), the retry is against Lukaz, Laid Low (the game's "N-1 - Echo Ridge (Lukaz, Laid Low)" encounter) | the transformation happens inside the first battle (Lukaz's power, Src.Game; StigroOP 2026-11-26: beating Lukaz, Laid Low ended the dungeon); no source shows a retry after that point |
| Progression.cs AZ2/Node014, AZ2/Node023 | Peterson Woods and Scamman Rock 500 gold / 600 XP | Src.Player: TalekithOP (2026-11-26); neither fight is in MyHotStream's videos |
| Progression.cs q_uw_victorias_secret | 650 gold / 1000 XP + Underworld Reinforcements | Midnight Special's Underworld counterpart; never seen |
| Progression.cs q_the_mithral_river | 750 gold / 1100 XP (300 gold default before) | the Redhand Raiders' values; the turn-in to Kentigern Slate is in no video (MHS Ardent's campaign videos end after Eurig, the Underworld run before Constantina) |
| Progression.cs AZ2/Node035, AZ2/Node048 | Pruitt Grove's Ardent side = the Underworld reward; Eurig's three equipment fixed | one run each (MHS UW 2017-09-01, MHS Ardent 2018-03-02) |
| Progression.cs AZ2/Node046, AZ2/Node056 | Mithral River (Constantina), Sporeburg: the 100 gold / 100 XP default | never seen on video |
| Dungeons.cs (Sister Midnight) | Cunning / Instinct totals | never seen (Vandersveldt parts 27, 28, 35: the 2016 client shows no form on the board) |
| Fortunes.cs | which fortune is drawn | random in the runs: 7 readings, the same gaal before the same battle gave Ruby and Diamond, one champion drew Ruby then Diamond |
| Hometown.cs | quest giver shown once the sparring match is won | the client's quest hint follows the partner's success line and the video shows that order (Amaz part 2), but no run tried the giver first. Other hometown videos checked 2026-10-31: none (KVC part 16's "Vennen intro" hit is a PvP deck screen) |
| Hometown.cs (dwarves) | the elder at the Quarry's NodeA | the client names the dwarf nodes NodeA..D: NodeB is the sparring partner, NodeC the quest giver (Src.Game); no dwarf run on video (rechecked 2026-10-31: no dwarf champion in any source) |

## Game content the mod does not place (audit of 2026-10-31)
Every conversation (2,297) and encounter scene (362) of the game files was checked against the map nodes, the dungeons
and the mod's code (dev commands `camp nodes`, `camp nodes AZ2`, `camp battleaudit`, `camp nodeaudit`, `camp convs -`,
`camp scene <filter>`). What is left out, and why:
| Content | Why it is not placed |
|---|---|
| Wild Heist, Wooly Bully, Yeti Family, Corrupted Pool (Pool of Corruption), Clan Oni, Ambush: 46 battles and their conversations | tagged `FutureRelease` in the game data: never released; no dungeon map or quest for them in the client |
| Doomsday Dwarf, Chaos Key, Sphinx, Skullzzor, Primal of Pain, Garden of Corruption, Frankie the Swine, Spear of Madness, Stolen Offerings, Master's Workshop, King Ook-Bok, Killing Time, The Depths of Blood, The Battle of Quash Ridge, Fury of Oberon, Rise of Slaughtergear, The Eye of Zakiir, A Friend In Need / In Deed, The Samurai / Sapper / Gladiator, Cave of the Dream Bear, Hunted, Wendigo Hunt, Battle of Daventry, Zodiac Bells, the RAIDs, GenCon 2015 Demo and other small sets | conversations only: no battle, map, deck or quest in the client (never released). No video shows them (the one OCR hit, JBStevenson part 11 1:54, is the AZ1 map) |
| AZ1 Node 72 / 76 "Blacksmith 3 / 4 - Reward" scenes | no such nodes on the AZ1 map prefab (Node 20's Blacksmith 2 is used) |
| "AZ2 - Node B0 - CUT - See Node 00B A" | marked cut in its own name |
| Horwich Sea: "Hag - Princess Revert" and the "06 B - Sea Witch - No Frog" battle | released data, but no run shows them: every fight (Vandersveldt parts 18-30, MHS Ardent 2017-02-07) opens with "Hag" and plays "Daphne in Distress", and MHS's win shows no dialogue during the battle. Its text ("you saw through my little transformation spell") fits the moment Daphne is saved; left out rather than guessed |

## Placeholders with no source expected (other modes, economy)
Arena, Battlegrounds, Siege, Store, prize packs, loot weights, the Wheel of Fate's reel colors and booster chest rarity: the original values
were server-side or came from other players; only new sources (forums, wiki, data mining) can settle them.

## Full list (generated)
| File:line | Comment |
|---|---|
| AccountRewards.cs:109 | PLACEHOLDER (see GrantLevelReward) |
| AiConfig.cs:221 | top those with modifiers for the AI. Which decks in which tier, and the modifiers: PLACEHOLDER (the original |
| AiConfig.cs:260 | Uruunaz and Zakiir, "extremely rare" (Src.Steam2016; PLACEHOLDER 2% of the common fights where they can |
| AiConfig.cs:274 | decks above, with modifiers for a large one (PLACEHOLDER: the attackers were players). |
| AiConfig.cs:284 | The AI's modifiers of the top tiers ("upgraded" decks): 5 more health, a card more (PLACEHOLDER).</summary> |
| AiConfig.cs:333 | PLACEHOLDER defenses (the original ones were other players'): 40 for gold, 10 for platinum, each 3 decks with an |
| AiConfig.cs:394 | Which boss in which tier: PLACEHOLDER (tiers 2-3 share the bosses, tier 4 their elite versions and Hogarth). |
| Arena.cs:133 | run and fight (which pieces: PLACEHOLDER). |
| Arena.cs:383 | One fight of each tier but the boss may carry a challenge (Src.HexCompendium; PLACEHOLDER: always one). |
| Arena.cs:565 | pouch, not always the same). The split by fight is PLACEHOLDER (it gives about 8,500 for such a run). |
| Arena.cs:573 | "Boss Win" chests (1 in tier 1, 2 after, PLACEHOLDER from the counts seen), a "Perfect Tier Bonus" chest for a |
| Arena.cs:574 | tier without a loss, a "Bonus" chest (seen twice, cause unknown: PLACEHOLDER, a tier whose challenge was won). |
| Arena.cs:624 | other sets: half each, PLACEHOLDER), sometimes stardust (Src.Video: "Common Stardust x2", "Rare Stardust"; |
| Arena.cs:625 | 20% PLACEHOLDER), rarely an arena equipment (Src.Zymmer list, see ArenaEquipment; not seen in 10 chests: 5% PLACEHOLDER). |
| Arena.cs:652 | A card of the game's booster sets (common 10, uncommon 3, rare 1: PLACEHOLDER weights).</summary> |
| Arena.cs (TunnelRandom) | The Tunneling challenge's card: PLACEHOLDER, a troop with Tunneling of the opponent's deck, else a random Tunneling troop of the game's sets added to it (a troop without Tunneling surfaced at once; 2026-11-25, the user's choice). No source: the game text only says "a secret tunneled card", no game card or video shows it, a Steam report (2016-07-15, ledeir) says "No unit was tunneled for the challenge"; the game's own cards give a troop without Tunneling +3 / +4 when they tunnel it (Quicksand, a Robot ability). |
| Arena.cs:819 | (Src.Game: ArenaPVE_Challenge_Body6 / 9). Played (cast) once the mulligan is over (PLACEHOLDER: when). |
| Arena.cs:824 | ..."), never seen on video. PLACEHOLDER: played once for the opponent (Runic: it speaks of every action) and for |
| Battlegrounds.cs:28 | draft timer are PLACEHOLDER (not known). The client's own screens are driven through its TournamentManager: |
| Battlegrounds.cs:48 | PLACEHOLDER |
| Battlegrounds.cs:62 | PLACEHOLDER: the limited gauntlets use the last set's boosters until the player chooses others (BoosterChoice; the server chose the product).</summary> |
| Battlegrounds.cs:64 | PLACEHOLDER: basic shards of each kind added to a limited pool (the deck builder needs them).</summary> |
| Battlegrounds.cs:66 | PLACEHOLDER: time to pick a draft card.</summary> |
| Battlegrounds.cs:253 | PLACEHOLDER prize: one booster per match won (unopened, to the inventory).</summary> |
| Battlegrounds.cs:759 | PLACEHOLDER: which PvP format the gauntlets' games had (the server sent it). Immortal: every PvP set (a |
| Battlegrounds.cs:1144 | Tournaments" for a constructed gauntlet (3 wins as well: PLACEHOLDER). One not owned yet. |
| Battlegrounds.cs:1283 | The stars at which the ladder's tiers start (the AI configuration's default tiers; PLACEHOLDER).</summary> |
| Battlegrounds.cs:1321 | past the iron ranks (PLACEHOLDER: the iron ranks of new players are not known) |
| Battlegrounds.cs:1371 | so a win gives 1 star). Never below 0 stars (PLACEHOLDER). Returns true if it was a ladder match. |
| CampaignBoat.cs:136 | of a voyage, 1 time in 3 (PLACEHOLDER chance; it fits 2 to 4 calm voyages before). Saves where a sea quest was |
| CampaignBoat.cs:148 | PLACEHOLDER: chance that Scylla and Charybdis wake at the start of a voyage.</summary> |
| Crafting.cs:92 | Unified gems a tier is worth: what a copy of that rarity breaks down into (1, 10, 100, 1000; Talekith's proposal: PLACEHOLDER).</summary> |
| DuelingPit.cs:21 | chosen deck against another of the five, piloted by the AI with its "- AI" version (which one: PLACEHOLDER, drawn |
| Dungeons.cs:428 | PLACEHOLDER: the blast's victim plays second |
| Dungeons.cs:604 | Which room: PLACEHOLDER, one battle room of the run drawn at random (not the final one); the original server |
| Dungeons.cs:774 | Brutecrown Bluff not played: PLACEHOLDER (Vargar) |
| Dungeons.cs:797 | seen: their totals (12-13, 14-15) and the limits between the seen ones are PLACEHOLDER. |
| Dungeons.cs:1156 | nothing. PLACEHOLDER only for the Tomb of Omens' glyphs (seven counters), never seen: 3 as the others. |
| Dungeons.cs:1287 | it stays (not seen: PLACEHOLDER). |
| Fortunes.cs:17 | [W__kpqC147U] 0:51, Fortune of Diamond). PLACEHOLDER: how the fortune is drawn (random here; the runs show |
| Hometown.cs:28 | PLACEHOLDER: the quest giver is shown once the sparring match is won (the client's quest hint follows the sparring |
| Loot.cs:65 | Dead packs (Src.LootTables2016). Both PLACEHOLDER by analogy. Src.Video agrees for Fort Romor: its packs |
| Loot.cs:105 | Legendary 1; Vandersveldt, Water Elemental, MyHotStream). A small sample: PLACEHOLDER precision. |
| Loot.cs:118 | Alachian Sea Pack's. Weights by rarity: see Zymmer.CardWeight (PLACEHOLDER by analogy with the AZ1 pack). |
| Loot.cs:120 | Clatterclank) come as a 1-in-100 extra, like the AZ1 table's unique equipment: PLACEHOLDER odds. |
| MemoryAudit.cs:58 | Below this largest free block of address space, a restart is advised. PLACEHOLDER: the crashes reported |
| Mercenaries.cs:270 | Where the challenges are: see Dungeons.PickMercNode (PLACEHOLDER). Not reproduced before 1.2.19. |
| Mercenaries.cs:272 | Gold per upgrade (the 2016 Steam thread; the same for every level and mercenary: PLACEHOLDER).</summary> |
| Mercenaries.cs:532 | Gold per rarity step for a dismissed mercenary (Talekith's proposal, 2026-11-30: PLACEHOLDER).</summary> |
| NodeScripts.cs:126 | Sapphire Gate: open once The Blood Beneath is accepted (PLACEHOLDER, inferred: user's choice 2026-11-05). The gate |
| PackContents.cs:15 | each card's or item's own chance. Not in the original game; the odds are the mod's (PLACEHOLDER where they are). |
| Packs.cs:31 | (common, uncommon, rare) of a wheel prize came (Zymmer.Wheel*); both as tabulated by Src.HexServer. PLACEHOLDER: the |
| Packs.cs:118 | (PLACEHOLDER chance), given when the opening is over. |
| Packs.cs:194 | PLACEHOLDER: uncommon 27%, rare 10%, legendary 4% (small samples; no source gives the odds). |
| Packs.cs:217 | no source found (PLACEHOLDER): 1 booster in 10 during the holiday (Sleeves.HolidaysNow, PLACEHOLDER dates), and |
| Packs.cs:258 | PLACEHOLDER: the gold in a gift box when its holiday has nothing left the player does not own (a chest's fallback).</summary> |
| Packs.cs:331 | that show it. The reel colors are independent: PLACEHOLDER red 20%, gold 5%. |
| Packs.cs:365 | an alternate art of the set (which one: PLACEHOLDER) |
| Packs.cs:372 | "Exclusive rewards": one of the set's wheel items (PLACEHOLDER, see the class). |
| Packs.cs:414 | gives a random PvP card of the chest's set (any rarity, every card alike: PLACEHOLDER) and a random PvE card of |
| Packs.cs:460 | PLACEHOLDER: how often a booster also holds one of its set's booster sleeves.</summary> |
| Packs.cs:534 | A set without a chest list: gold (the account chests' old PLACEHOLDER). |
| PrizePacks.cs:20 | PLACEHOLDER (the sleeves are the game data's own: "Available in the 2018 Siege Pack" / "Cosmic Coin Pack"). |
| PrizePacks.cs:34 | PLACEHOLDER sets: the PvE promo cards and the alternate arts of the 2018 set (Doombringer, set 9).</summary> |
| PrizePacks.cs:43 | PLACEHOLDER odds: PvE card 40%, alternate art shard 20%, sleeve 15%, alternate art card 10%, equipment 10%, mercenary 5%. |
| PrizePacks.cs:57 | "Nearly 1 in 3" a booster; sleeves "one of the rarest things" (PLACEHOLDER 5%); otherwise an alternate art card. |
| Progression.cs:23 | a PLACEHOLDER chosen for the mod, to be replaced when better information turns up. |
| Progression.cs:152 | Underworld and Ardent runs, Vandersveldt), values of the Dec 2016+ client; PLACEHOLDER where noted. |
| Progression.cs:181 | Finanif: not read |
| Progression.cs:205 | ---- AZ2 map battles (Src.Video, MyHotStream Underworld and Ardent runs; the same for both factions: PLACEHOLDER |
| Progression.cs:285 | { "kukatan/NodeQ", new Reward { Gold = 600, Xp = 525, Source = Src.Placeholder, Note = "Tomb of Omens never fought on video" } }, |
| Progression.cs:322 | Seen on video: Necrotic, Elf, Human (KVC); the other five follow the same rule (PLACEHOLDER: inferred). |
| Progression.cs:560 | Gold of a quest whose reward is unknown. PLACEHOLDER.</summary> |
| Progression.cs:575 | if (!QuestRewards.TryGetValue(script, out r)) r = new Reward { Gold = QuestGold, Source = Src.Placeholder }; |
| Progression.cs:773 | no list for that set: the old PLACEHOLDER gold |
| Progression.cs:809 | "BoosterPack_Content_Combined" text; before 1.2.10 13 commons and 3 uncommons). PLACEHOLDER: the top card is |
| Progression.cs:812 | their common slots take uncommons (PLACEHOLDER, the real PvE pack content is unknown). |
| Progression.cs:928 | set), commons:N (PLACEHOLDER: random commons of the current set for the wiki's "fixed |
| Progression.cs:1011 | much: PLACEHOLDER (the wiki's table says "Stardust"). Before 1.2.19: 300 gold. |
| Progression.cs:1019 | card, and at which level of the row: PLACEHOLDER (level 22). Before 1.2.19: nothing. |
| Progression.cs:1028 | contents from Zymmer's notes (Src.Zymmer), "chests" a common chest, "rarechest" a rare one (PLACEHOLDER). |
| Progression.cs:1031 | PLACEHOLDER: tournament entry tickets have no offline use: a current set booster instead. |
| Progression.cs:1046 | level: PLACEHOLDER). |
| Progression.cs:1059 | Random cards of a set (rarity 0 = any of common/uncommon/rare, weighted 10/3/1: PLACEHOLDER).</summary> |
| Progression.cs:1149 | no account XP for Siege battles: PLACEHOLDER, not known |
| Progression.cs:1150 | same for the Battlegrounds: PLACEHOLDER |
| PveFullSets.cs:25 | the TemplateManager when the store is built. Price PLACEHOLDER (see GoldPrice). |
| PveFullSets.cs:29 | PLACEHOLDER gold price (written as the other platinum-era products: converted by the account's price settings).</summary> |
| Redeem.cs:150 | Breastplate), Naive Lackey (Callow Clogs), Blightbark Thrall (Blightbark Gauntlets). PLACEHOLDER: 4 copies |
| Siege.cs:619 | PLACEHOLDER: the other defenses of the list are attacked by simulated players (how often and how well is not |
| Sleeves.cs:20 | - "Obtained by opening [set] Booster Packs": sometimes in an opened booster (PLACEHOLDER chance, Packs); |
| Sleeves.cs:22 | - "Awarded through Account Leveling": the account level rewards "sleeve" (Progression; which one: PLACEHOLDER); |
| Sleeves.cs:25 | - "Obtained through Gauntlet Tournaments or Steam": a constructed gauntlet run with 3 wins (PLACEHOLDER: the |
| Sleeves.cs:27 | - "Awarded during the [year] [holiday] Holiday": playing during that holiday (Holidays, dates PLACEHOLDER), with one |
| Sleeves.cs:153 | The game's holidays and when the mod holds them (PLACEHOLDER dates: the sleeves name the holidays, not their |
| Sleeves.cs:253 | after the other, a season every two months (6 a year, as the sleeves of 2017-2021; PLACEHOLDER: their dates), |
| SpecialPacks.cs:15 | - Full sets (FullSet): one of every card of the set (PLACEHOLDER: one copy); |
| SpecialPacks.cs:17 | Src.Game): 6 commons, 2 uncommons and 1 rare of the pack's set, of its race (PLACEHOLDER contents); |
| SpecialPacks.cs:21 | legendaries, or chests" (Src.Game): 12 commons and 4 uncommons (PLACEHOLDER counts, a booster's); |
| SpecialPacks.cs:23 | shards drawn at random (and shardless cards), no chest (PLACEHOLDER: a booster's counts); |
| SpecialPacks.cs:24 | - Kismet's Draft Pack (KismetPack): a booster's counts drawn from every booster set (PLACEHOLDER); |
| SpecialPacks.cs:25 | - GenCon 2016 Booster Pack (GenconPack, Herofall): a Herofall booster's cards (PLACEHOLDER); |
| SpecialPacks.cs:31 | Prices: PLACEHOLDER (see GoldPrice). |
| SpecialPacks.cs:57 | PLACEHOLDER gold prices.</summary> |
| SpecialPacks.cs:157 | PLACEHOLDER gold price of a gift box in the store ("additional items in the store" only, Store.ExtraItems).</summary> |
| SpecialPacks.cs:171 | (Src.HexCodex, Src.Zymmer; PLACEHOLDER contents). Empty when the player owns them all. |
| Store.cs:23 | for gold: the gold price is a PLACEHOLDER. Bought packs had about a 2% chance of a bonus |
| Store.cs:28 | Gold price of a booster. PLACEHOLDER (no source: gold only bought packs from players, ~22,000 on the auction house in 2016).</summary> |
| Store.cs:117 | Gold per platinum: the boosters' 200 platinum (Src.Forum2017, also their base price in the game data) sell for 2000 gold. PLACEHOLDER ratio.</summary> |
| Store.cs:122 | Gold per Siege Sack and per Cosmic Coin by default (Talekith, 2026-11-17: a 100-coin pack for 1,000 gold). PLACEHOLDER ratio: nothing ever sold both for gold and for these currencies. |
| Store.cs:172 | PLACEHOLDER gold prices of products without a known price.</summary> |
| Store.cs:175 | Gold prices of stardust (Common, Uncommon, Rare, Legendary, Promo; PLACEHOLDER: a player's memory of the original store (Criesener), which |
| Store.cs:187 | ones' proportions to the Howling Plains pack (PLACEHOLDER). |
| Store.cs:243 | PLACEHOLDER gold price of a Kismet's Reserve pack (2 PvE cards, 4 equipment and a mercenary, see Zymmer.KismetBundle).</summary> |
| Store.cs:596 | "Available in the [name] Kismet's Reserve Pack" (Src.HexCodex): its sleeve, once, in 1 pack in 5 (PLACEHOLDER). |
| StoreIcons.cs:22 | "PLACEHOLDER" picture: a related product's banner (see Related); the Random Previous Kismet Pack's missing model |
| StoreIcons.cs:34 | Banners the game ships as a "PLACEHOLDER" picture (Src.Game, icons.ab): Dead of Winter Primal Pack's. Replaced |
| StoreIcons.cs:256 | The product whose banner (and model) a product without one shows (PLACEHOLDER, a mod choice: the original |
| Zymmer.cs:16 | PLACEHOLDER unless noted. |
| Zymmer.cs:138 | pack (Src.LootTables2016, 1,162 packs). Used for packs the loot tables do not cover (AZ2): PLACEHOLDER by analogy. |
| Zymmer.cs:289 | card of the set. Which one: PLACEHOLDER, any, evenly (only Set 1's three are reported, and second hand). |
| Zymmer.cs:349 | alternate art of the set (PLACEHOLDER). |
| Zymmer.cs:357 | Items per chest: 1, 2 for a legendary chest, 3 for a primal one (the client: "Legendary and Primal chests will have additional items"; how many: PLACEHOLDER).</summary> |
| Zymmer.cs:494 | What one pack gave (here: the whole theme, once) is PLACEHOLDER. |
