# Rabbit+ for Rabbit & Steel

In Reloaded-II, select Rabbit+ and open Configure Mod. Toggle shop refresh, upgrade freeze, and chest reroll separately. Restart the game after changing settings. All three start enabled.

[Download Rabbit+](https://github.com/ungodlyaura/RabbitPlus/releases/latest) · [Installation](#install)

## Version 0.10.6

A second Steam connection can reuse a previous client slot. Rabbit+ now retires the old heartbeat on native disconnect, refreshes lobby admission and waits for a fresh handshake. Everyone should update together.

Open **Options → Keybinds** and select **Normalize Input** beside **Reset Controllers**. This setting saves immediately. Enable it before joining with your first device. Already seated local players stay separate. The **;** and **F10** shortcuts open only the DPS panel.

The result screen reads equipment from the expanded party inventory on both defeat and victory. The Discord activity image now has a red plus.

### Discord Rich Presence

Open **Reloaded-II → Rabbit+ → Configure Mod → Discord**. Presence, character, level, current HP, stage and GitHub are enabled by default. Each can be switched off. Restart after editing Reloaded-II settings.

**Allow joining my Steam lobby** is off by default. Enable it on the host to share the Steam lobby and owner IDs with Discord for invites. Friends should launch the same mod version first and join from the title screen. Steam lobby permissions still apply. When native Join is active the details link to GitHub. Other activities have a GitHub button.

Windows uses the Discord desktop app. On SteamOS and Linux, run `bash install-discord.sh` once in the installed mod folder to enable the desktop Discord bridge. It requires Python 3 and systemd user services. The bridge runs while the mod updates its local status file. For another Proton library, set `RABBITPLUS_STATUS` to the full path of `pfx/drive_c/users/steamuser/AppData/Roaming/RabbitPlus/discord.json` before installing. To stop it, run `systemctl --user disable --now rabbitplus-discord.path` and `systemctl --user stop rabbitplus-discord.service`.

### Inventory and controls

Inventory now draws held items for the party using the expanded row layout. Clearing potions between rooms preserves all four skills and their shop selection targets.

Under **Configure Mod → Controls**, enable **Normalize keyboard and controller** and restart the game to use both devices for one local player. A key press switches to keyboard. A controller button or stick movement switches back. Unplugging the active controller falls back to keyboard. This option is local and off by default. Leave it off for couch co-op.

## Version 0.10.3

The plus sign follows the standard and Extra Mode title layouts. Chest navigation waits for registered targets. The expanded party loot table fixes a crash during chest opening. The teammate visibility shortcut moved from V to H to keep Defensive independent.

The standard Steam lobby now uses the game's client slots for active players. The tested Windows game build exposes 12 slots, including the host. Install this version on every device and restart the game. Use a Friends Only lobby with matching settings. The normal four-player layout remains in use if the executable is unrecognized. Check Join.log for `allocated party width` and `Steam lobby capacity`.

Press **H** or click the **left stick (L3)** during gameplay to toggle teammates between full opacity and 25%. The change is local. Online players on your device stay visible. In local multiplayer, player one stays visible.

The bottom HUD scales to fit parties over four. Enemy HP continues the game's increase from three to four players for each extra player. Shared chest picks now grant copies even when players have empty inventories. Turn off **Allow shared chest picks** on all devices for contested rolls.

Large parties are experimental. The Deck test used one Steam host and generated player slots. Independent Steam peers and every boss pattern have not been verified.

## Version 0.9.5

Update every player before connecting. After chest resolution the host sends each final loot list. Clients check the room, owners and character before adding missing copies. This check uses the late join networking option. Look for `chest verified` in Join.log to see which items were repaired.

Support reports track delayed attacks and shortened GCDs. The first events of each round are sampled in Join.log with times in milliseconds relative to the start of combat. Cast slots 0–3 mean Primary, Secondary, Special and Defensive. Haste mask bits 1, 2, 4 and 8 identify players 1–4. A zero mask means no ally Haste was credited.

## Version 0.9.4

Co-op chests use five rewards plus Reroll after the opening chest. Shop catch-up opens only for the guest choosing loot. Hammermaid previews include weapon-specific bonuses and compare banking Special uses with immediate spending.

Reconnect repairs missing player spawns outside shops and verifies inventory ownership against the party roster. All peers must update together. Continue preserves cleared rooms and shops and can recover them from same-run checkpoint history.

Character selection outlines Adept skins in red, Master skins in purple, and both Extra Mode rewards in gold. Standard skins keep their white outline.

The expanded chest uses two centered rows of equipment with Reroll above them. All rewards show their native description boxes together. The same layout applies after rerolling and during expanded catch-up choices.

## Version 0.9.0

All co-op players need this release. The mod ID is now `rabbitsteel.plus`. When upgrading, disable the old `rabbitsteel.shopreroll` entry and move its folder out of Mods before installing. Enable only the new Rabbit+ entry. The run saves stay under RabbitPlus in AppData.

- The first opened chest doubles its normal number of equipment choices, up to ten across two rows. Both pages draw across treasure sets. The usual reroll switch still applies. Endless repeats keep their existing chest rules.
- The host sends the reroll voters and replacement stock. The cursor skips empty chest slots. The inventory rebuilds its selection targets on party changes. Shop navigation checks for intermediate upgrades between potions and Refresh Shop.
- Rejoining players can revive in the current battle. The mod guards against duplicate spawn requests, clears stale input assignments and releases old client connections on returning to the menu.
- DPS previews default to on. Gold only changes the rotation cache for builds that cross a gold-dependent effect threshold. Level multipliers apply after simulation. See [the DPS catalogue](DPS_AUDIT.md) for per-item and skill details, assumptions and known gaps.
- Support attribution reuses memory across hits. Join.log includes occasional combat load samples during heavy fights.

### Solo debug menu

Press **F8** after choosing your character in offline solo play. The game keeps running. The menu shows available controls and avoids keys bound to gameplay. The usual keys are **1/2** to move between fields, **3/4** to adjust, **5/6** to adjust by ten steps, **7** to apply and **8** to cancel queued travel. Hold adjustment keys to repeat. Press F8 again to close.

You can edit health, maximum health, gold, EXP and level, and change game speed from 25% to 300%. For items, skill upgrades or travel, finish the room and close the shop, chest and inventory first. Stage and room changes take effect at the next exit. Choosing a stage loads its first playable room. Room selection uses the current stage. Max health overrides and speed are session controls. Other edits can become part of a normal Continue save.

## Version 0.8.2

Endless repeats replace timed boss wipes with continued attacks from the current phase. The game logs each suppressed deadline and each one-second fatigue penalty in Join.log. All players need the same build.

## Version 0.8.1

Endless chests offer equipment only, with no reroll. Held skills skip unavailable charges and cooldowns before the game picks a skill. The Join log records each absorbed shield hit.

## Version 0.8.0

All peers need this version. Held skill input skips crossed-out hotbar slots. Returning players stay down until the fight ends, then revive with at least one heart. Inventory packets are smaller, and the host log distinguishes delayed restoration from missing acknowledgements. If a chest offer arrives late, the client can reconstruct the reroll from the native first page.

## Version 0.7.9

Inventory creation reserves space for a run. If the inventory needs to grow, Rabbit+ extends its empty slot arrays before rebuilding the hotbar. This addresses the crash while opening a shop with an almost-full inventory.

## Version 0.7.8

Remote shop purchases no longer rebuild the visible shelf in the usual case. The Join log records each purchase and the level, gold and inventory counts saved for each player. Previous checkpoints are kept in the local `Continue-history` folder so an overwritten save can be recovered.

## Version 0.7.7

Corrected loot capacity checks when restoring a run. The native row size counts items and can be zero for an empty inventory.

## Version 0.7.6

Loot inventory growth handles unused player slots. Continue and Endless retries preserve any loadout that cannot be applied immediately. Shop stock messages are applied during the inventory update, and the log records the last game event after a crash as well as details of a failed inventory restore.

## Version 0.7.5

All Steam players need this version and matching gameplay settings. Rabbit+ now saves individual shop offers and frozen upgrades by Steam account and local player order. A returning player receives their own offers even if their party slot changed. A confirmed exit can dismiss a shop that stayed open on a client. Room updates can travel independently of a large inventory transfer.

## Version 0.7.4

Update everyone in the lobby together and restart the game. This version changes the Steam message format. It splits large transfers, reduces end-of-fight traffic and clears stale connection data after a disconnect. A small support report can be lost on a poor connection. A client that missed the exit signal can retry the normal exit after repeated confirmation that the host is one room ahead.

Endless speeds up enemy warning effects, countdowns, movement locks and attack animations along with attack patterns. Player controls and the global clock keep their normal speed. The Join log records the timers encountered and any recovered room transitions.

## Endless mode and shared picks (experimental)

Both switches default to on. Use **Configure Mod → Run → Endless mode** or **Loot → Allow shared chest picks** to change them independently. Restart after changing settings. Everyone in a Steam lobby needs the same version and gameplay switches.

At victory, select **Endless Run** in the results menu to vote for another loop. Use the regular exit buttons to leave. Each device gets one vote. The host waits for all connected clients before restarting through the game's normal victory flow. The mod then restores characters and equipment. There is no Endless hotkey.

After the Endless restart, use the normal Join control once per player. Rabbit+ selects the previous character and palette and then advances the party.

**Ctrl+End** uses the game’s pause transition to open the victory menu for testing with Endless enabled. In offline solo play, join a character and press it while free to move in the starting room, a closed shop or a cleared battle or loot room. This replaces the current session when you restart. It skips the win room and protects the Rabbit+ Continue checkpoint during the test loop. Return to the title screen to end testing.

Version 0.7.1 saves character palettes for Continue and reconnect, clears a purchased frozen upgrade, and corrects damage forecasts for delayed Druid explosions, conditional gem attacks and duplicate burn effects. Old saves with a missing palette cannot reconstruct the original selection.

Each loop starts a freshly seeded route at the same difficulty with your build. Enemy health quadruples each loop (1×, 4×, 16×, 64×). Enemy attacks, bullets and scripted movement gain ten percentage points per loop. Enemy hits still deal two hearts. Each player gets up to three shield blocks per fight. Five seconds of invulnerability within seven seconds triggers one second of vulnerability, marked by a white X on a red disc overhead. Recasting protection or taking a hit cannot shorten that second. A new window starts after the penalty. Outside the penalty ordinary damage resets fatigue.

During repeats, gold rewards are halved. Odd coins carry forward to the next award for that player within the loop. Endless chests draw equipment across treasure pools and have no reroll, including missed chests. Tranquility and Stoneskin share the same three blocked hits per player per fight. The opening run keeps its original balance and loot pools.

Shared picks let players take copies of the same chest reward on either page. Reroll is still a separate choice. Turning sharing off restores the game's contested rolls. Loot capacity expands in batches as you collect items, including when restoring a larger saved inventory. Very large inventories may exceed the native HUD or the 64 KiB multiplayer snapshot limit.

## Kit DPS preview (experimental)

Press **;** or **F10** to open or close the in-game panel. Previews start enabled. Use **Configure Mod → Inventory → Show DPS estimates** to change the startup setting. The panel toggle lasts for the current session. The panel uses keyboard shortcuts and leaves gameplay running. Use the keys printed beside the settings. By default **1** toggles previews, **2** and **3** change the target count from 1 to 8, **4** toggles Defensive, **5** and **6** change the fight length, **7** toggles Receive ally buffs, and **8** toggles Show assist DPS. Both ally options start off. The panel checks game bindings and can substitute other keys. On Steam Deck, map a back button to the opening key and use the keyboard for the settings.

The suggested rotation summarizes the highest-scoring simulated strategy for your equipped kit. It looks for repeating attack patterns, follow-ups, charged attacks, skipped moves and timing. It never plays the game for you. Turning off Defensive excludes casting it, while passive modifiers stay equipped.

A background worker compares strategies for each loadout and setting combination. With previews enabled, the E inventory shows estimated DPS for your equipped kit in the upper right. Chest estimates start on entry to the loot room. Shop entry starts background forecasts for your class’s skill upgrades and available potions before the shop opens. Descriptions refresh when pending estimates finish. An offered item shows a signed change such as `+35 dps`. A held item shows its contribution compared with removing one copy. A damage effect that doesn't help the current rotation can show `+0 dps`. Pure utility normally has no line.

Shop potions show their estimated change to your current build. Equipped potions are included until they leave your inventory. Luck increases eligible trigger chances and adds half its bonus to ordinary crit chance, up to 60%. Ballroom Gown raises the base 30% crit chance to 35%. Fire and Darkness potions fire once at their own delay, so the selected fight duration matters.
During Flow-Dex, the rotation search compares repeated Secondary casts with the normal rotation. Druid can replace an active field with a boosted field. The estimate credits the replaced field only for the time it was active.

The simulator compares rotations with and without Defensive for Demon Horns, Firescale Corset, Flamewalker Boots and the transforming robes. It applies an independent hidden delay to each ability after use, even if you reset its cooldown.

An equipped skill shows sustained DPS using only that button, with passive modifiers and automatic loot still active. An offered gem shows only the signed change to the full rotation. Other skills are never pressed in a standalone trial, so effects requiring another button can be unavailable.

Fight length defaults to 30 seconds. Choose 5, 10, 15, 20, 30, 45, 60, 90, 120, 180, 240 or 300 seconds to compare burst and sustained rotations. Short trials include opening actions and only the portion of supported fields and summons that fits within the selected window.

**Receive ally buffs** defaults to off. When enabled, Rabbit+ uses the other players’ equipped skills and loot visible on this device. Each ally gets a simulated rotation chosen for support. The projection counts only your own damage. Supported effects include Warcry, Haste, Super, Elegy, Smite, Shadowcry, Hex, Antihex, Shadowcurse, Curse, Sap, Bleed, Lucky, Vanish, Wavestrike, Flash-CHR and Lullaby Harp's Defensive reset. Identical timed effects wait for the earlier effect to expire. Three Dancers with five-second Warcry and fifteen-second cooldowns can cover a whole fight. The Defensive toggle controls your own button. Allies can still use theirs. This assumes ideal proximity and timing. Random buff selection, ally-to-ally chains, missing remote equipment, damage-triggered effects and complex multi-effect interactions can differ from gameplay. No extra network messages are sent.

**Show assist DPS** estimates the extra damage per second your rotation gives teammates. Rabbit+ compares their simulations with and without your supported effects, then sums the differences. Inventory shows your overall contribution. Offered items and gems show the change in that contribution beside personal DPS at the bottom of the description when nonzero. This uses the rotation chosen for personal DPS and assumes allies stay in range. It is independent of Receive ally buffs.

Ancient Opal Special builds damage on successive uses, starting from an unbuffed cast. Ancient Emerald Defensive grants pet protection on Special even with manual Defensive disabled. The estimate assumes you are close enough to benefit. This protection neither restores a Secondary use nor ends Demon Horns. Automatic skills and manual locks are tracked separately.

Shadow Ruby Primary gains Omegacharge from simulated invulnerability. The estimate assumes the distance requirement for Shadow's leap is met and models one pending Ruby charge. Actual results depend on positioning and Shackles. Pocketwatch and Winter Hat require a positive ability GCD within their cutoff. An internal delay after an off-GCD move does not count.

Each trial assumes continuous uptime. Area attacks assume the selected enemies are grouped in range. The simulator compares fixed orders and repeating patterns against strategies that react to available charges, procs, buffs and cooldowns. It adjusts attack priorities for the build and keeps the highest simulated result. This is a bounded search and cannot guarantee a global optimum. It includes expected critical damage (30% at 1.75× by default), player level and supported self buffs. Random effects use repeatable samples. Previewing equipment never changes live equipment or combat RNG.

Estimates use game tables and rules derived from the installed English descriptions. The simulator does not execute combat scripts. Unusual upgrades, transformations, stack limits, cooldown chains, status effects, pets and proc interactions can still differ. Target limits, splash and projectile spread are approximate. Trinkets, random buff selection, movement distance and movement downtime are excluded. Short fights can differ substantially.

With previews and support tracking enabled, the local Rabbit+ Join log records a `dps audit` summary after each fight. It includes the loadout, predicted sustained DPS, observed DPS, damage by slot where available, and up to 48 skill uses with relative timing. P, S, X and D denote Primary, Secondary, Special and Defensive. These diagnostics stay on the device.

## Continue Run (experimental)

Choose **Continue Run** above **New Run**, then solo or host. Rabbit+ uses the starting area briefly to select the saved character and enter the checkpoint automatically. Checkpoints are made after battle rewards, after chest selection finishes and at shop entry. Walk right from a cleared room to start the next encounter. Rabbit+ updates the shop checkpoint with purchases, gold, refreshed offers and frozen upgrades. Earlier versions did not record the full shop inventory, so an old checkpoint may generate a different selection the first time it loads.

For co-op the original host chooses Continue Run. Enable late join on all devices, use matching versions and invite friends through Steam. Returning guests keep their class. A new guest can choose one. The host tracks guests by Steam account and local player order, including previous chests, rerolls and claimed rewards.

Older shop saves are supported. An older save that points into a fight or unopened chest needs a safe backup from the same run. Otherwise Continue Run reappears after the next eligible checkpoint.

The single local save is at `%APPDATA%\RabbitPlus\Continue.json` with a previous-scene backup at `Continue.json.bak`. It contains Steam IDs. Keep it private. Saves do not sync between devices. Live menu navigation, stage transitions, and co-op recovery still need in-game testing. Defeat hides Continue Run. Press **Ctrl+R** on the title screen to test the most recent safe checkpoint, including a defeated run, then choose solo or host. Your next checkpoint replaces it. New saves preserve Floof Ball damage. Older saves lack that information.

## Support statistics (experimental)

Enable **Support statistics** under Results. Keep it enabled on each device for full party coverage. The game’s original average DPS for the last fight and nonzero support values stay above each player through chest and shop rooms until the next fight starts. Total damage and the average DPS across the entire run appear only on the end screen. Victory and defeat cards add combined totals and average DPS weighted by fight duration. Run totals are included in new checkpoints.

* **assist dps 200+** means 200 estimated extra damage per second from direct buffs and enemy debuffs. The plus marks help with an ally’s GCD. It adds no guessed damage. Simultaneous copies of the same named bonus share credit once. A refresh of a single status follows its current owner. Self bonuses are excluded.
* **gcd reduction ~1.2s** estimates the time saved on observed GCD starts with ally Haste. A 1.2s lock would have taken 1.5s without Haste. Zero locks, locks at the 0.3s floor and overlapping self Haste earn no credit. Fixed-duration replacements such as Quickdraw are excluded.
* **cooldown reduction** counts the seconds actually removed from allies’ running cooldowns by observed reductions or resets. A reset on a ready ability adds zero.
* **hits blocked** counts protected contacts, with three seconds between credits per ally. For evasion that skips native hit checks, the tracker samples bullets and circles. Other shapes, very fast projectiles, overlapping shields and effects outside the tracked scripts can be missed or misattributed.

Support numbers are estimates. Ally bonuses use attack creation time and enemy vulnerabilities use hit time. The tracker keeps up to 256 recently consumed damage effects for delayed hits. Rabbitluck estimates crit uplift only when live luck and crit values are available. It does not assign random loot procs to a particular ally. Direct bonus rates follow the installed game’s status descriptions. Stacking, delayed attacks and network timing can affect accuracy. Score messages only affect the display.

## Late join and reconnect (experimental)

All players need Rabbit+ 0.10.6 and matching gameplay settings. Use a Friends Only Steam lobby with an open slot. Late join is enabled by default. Disable **Late join and reconnect** on every device to use normal lobby admission.

Joining in a shop transfers the host’s room layout. The host sends the shop stock to the new client after room entry. Character spawning waits until the host closes the shop menu.

A spectator can use the native join prompt to select a character during battle. Spawning is queued until after victory or free movement in a chest room. An active loot vote must finish first. Returning players automatically resume their saved class and palette. If their previous character remains in the same fight, Rabbit+ reconnects them to that character in the knocked-out state and lets the native revive meter work during battle. Otherwise it queues their return for free movement after a fight, in a chest room or at a shop. Host migration is unsupported.

Under **Missed chests (host)** choose **Choose** (default) or **Random**. Missed choices use the normal chest controls. Everyone sees the items and only the guest owed that choice can take one. Leaving before a reward is awarded leaves that choice available. Choose offers unclaimed originals and a single reroll when alternatives remain. Random draws from both sets. The host serializes choices to avoid duplicate claims. Empty pools are skipped. Wait for catch-up to finish before walking right. The exit hold times out after 90 seconds without a pick.

Live multiplayer verification is pending. Mid-battle visual sync, progress through the next room, equipment effects and exact inventory restoration are experimental. Snapshots include gold, level, current HP and item IDs and levels for the hand, potions and weapons. Trinket/ring restoration and transient combat state are not fully implemented.

For diagnostics, collect both players’ `%APPDATA%\RabbitPlus\Join.log` after a test. On startup, earlier sessions are archived beside it as `Join-YYYYMMDD-HHMMSS-fffZ.log` using the last write time in UTC. Old logs are retained until you delete them. A native crash may stop the log without a stack trace. On Proton use the Steam game's prefix under `steamapps/compatdata/2132850/pfx/drive_c/users/steamuser/AppData/Roaming/RabbitPlus/`. Logs contain UTC times, native events, lobby readiness, slot numbers and game IDs. They omit account IDs, passwords and chat.

## Refresh the shop

Refresh a shop's potions and upgrades for 15 gold. The new potions and upgrades exclude the previous selection except the upgrade you froze. If the shop cannot supply a complete replacement, the refresh costs nothing. Full Heal and Level Up are standard services and stay in the shop. The refresh button sits beside Exit Store and shows when you need more gold.

Select **Refresh Shop** with the shop's usual selection controls and activate it the same way you select other shop controls. You can also click it with the mouse.

## Freeze an upgrade

Select or hover a shop upgrade and press **F** on keyboard, or select it with a controller and click the **right stick (R3)**. Both shortcuts appear at the top of the shop. A filled blue square marks the frozen upgrade, and its gem stops floating and sparkling. It stays at the same price during rerolls and carries into the next shop in the current run. Use the shortcut again to unfreeze it, or use it on another upgrade to replace it. Frozen stock is tracked while the game is running.

## Reroll chest loot (opening run only)

In solo play, select the **Reroll** tile with the normal loot controls. You can reroll once per chest, for free. The reroll uses fresh items first and only draws from the original selection to fill slots the pool cannot replace. Each chest has its own Reroll tile.

## Steam co-op

All players need version 0.10.6 enabled with matching gameplay switches and the same Rabbit & Steel game version. One player hosts a **Friends Only** lobby. The host applies refresh and freeze requests. Refresh costs the player who pressed it 15 gold. Each player refreshes their own stock and carries their own frozen upgrade.

At a chest, each player picks an item or **Reroll**. The game resolves contests and awards the first round of items. Everyone can view the alternate items. Players who picked **Reroll** can claim them. Shared picks are enabled by default. Disable shared picks to use the native contest rolls.

Select a shop upgrade and press **G** online or click the **right stick (R3)**. The shop shows the shortcut next to the freeze hint. The keyboard uses **F** in solo play.

The mod uses RNSReloaded's modded matchmaking version. Disable this mod and restart the game to return to vanilla matchmaking.

## Install

1. Set up [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II/releases) for `RabbitSteel.exe`. On Linux or Steam Deck, use the [Reloaded-II Proton guide](https://github.com/Reloaded-Project/Reloaded-II/blob/master/docs/LinuxSetupGuideNew.md).
2. Install [RNSReloaded](https://packages.sewer56.moe/packages/rnsreloaded) and its dependencies in Reloaded-II.
3. Drag the ZIP onto the Reloaded-II window. Select Rabbit & Steel, enable **Rabbit+**, and use **Launch Application**. On Proton, use Steam with the configured ASI loader.

If drag-and-drop does not respond, extract the `rabbitsteel.plus` folder directly into the `Mods` folder beside `Reloaded-II.exe`. The manifest should be at `Mods/rabbitsteel.plus/ModConfig.json`.

Share the ZIP as-is. Each player needs the loader and framework. This is a runtime mod installed through Reloaded-II. Disable it there to uninstall the feature.

## Build

Run `./build.sh` with the .NET 8 or newer SDK, Python 3, and Git. The script builds the plugin and writes the ZIP to `releases/`. The VS Code workspace opens the mod and the local development dependencies. The installed game and loader paths in the workspace are specific to the development machine.

Developed against Steam build `26545468` and RNSReloaded `1.1.23` (`4de9599d2e134a0d66ef9c3497b93cfe076256ed`). This mod relies on game scripts and object events, so check compatibility after a game update.

### Offline gem regression sweep

Build the tests in Release, then run RunTests.dll with RABBIT_DATA pointing to the installed Data directory and RABBIT_GEMS pointing to tests/GemOverrides.txt. The optional fixture uses numeric overrides extracted from the local build. It is approximate where values are generated at runtime, and never used by the mod. The sweep compares each upgrade with an unequipped base kit over 60 seconds with one target, defensive use enabled and no incoming hits. The simulator also checks specific interactions in shorter fights. A zero can be correct for protection, on-hit reactions or cooldown resets without a suitable cooldown. Four random Grenadier and Shadow upgrades display Random DPS.
