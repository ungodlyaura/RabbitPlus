# Rabbit+

A Rabbit & Steel mod for longer runs, bigger parties, and more control over your build.

## Install with Reloaded-II

1. Download **Setup.exe** from [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II/releases/latest) and run it.
2. In Reloaded-II, choose **Add Application** and select **RabbitSteel.exe**. To find it in Steam, right-click Rabbit & Steel and choose **Manage → Browse local files**.
3. Select Rabbit & Steel in Reloaded-II and open **Download Mods**. Download **RNSReloaded**, then **Rabbit+**. Accept any required dependencies.
4. Enable both mods for Rabbit & Steel and click **Launch Application**.

For co-op, everyone should use the same game and Rabbit+ versions. Choose **Friends Only** in Steam.

<details>
<summary>Optional manual installation</summary>

With RNSReloaded installed, download the [Rabbit+ ZIP](https://github.com/ungodlyaura/RabbitPlus/releases/latest). Extract it and drop the `rabbitsteel.plus` folder into Reloaded-II’s `Mods` folder. Enable Rabbit+ in Reloaded-II.

</details>

# Features

### Loot & shops
- **Shop reroll** — Refresh upgrades and potions for 15 gold, independently per player.
- **Freezing** — Reserve one gem or unbought potion for the next shop, protected from rerolls. Buying it clears the freeze.
- **Permanent potions** — All except Golden cost twice as much and last the run. Quickening and Luck halve each successive bonus. Steel adds 0.5s per copy, Vitality caps at two and Regeneration adds one heart per copy when opening a chest.
- **Fire and Darkness** — With permanent potions on, Fire deals up to 35% of enemy max HP across the party after 2s. Darkness boosts the holder’s damage after 40s, up to +105%.
- **Potion stacking** — Matching potions share one icon with a count. No three-potion inventory limit. 
- **Chest reroll** — Once per chest, with fresh choices for participating players.
- **Expanded chests** — 10 random items in the first chest, five thereafter.
- **Loot timer** — Choose no limit, instant picks or 5–30 seconds in five-second steps. Players who run out of time get a random item.
- **Shared loot** — Multiple players can take the same item.
- **Uncapped inventory** — Expandable item capacity.

### Multiplayer
- **Expanded lobbies** — Choose 1–4 players or Unlimited (up to 12 on the current game build), with HUD and enemy health scaling.
- **Public lobby browser** — See the Rabbit+ version, player count, run status, join options and Endless loop. Rejoin labels use this device’s play history.
- **Late joining** — Spectate ongoing battles, then choose from unclaimed loot or receive random items for missed chests.
- **Reconnecting** — Restore character, equipment, progression and shop state.
- **Teammate transparency** — Toggle with H or L3. Adjust opacity in **Options → Faded Allies**.
- **Discord Rich Presence** — Customizable stats, Steam lobby joining and GitHub integration. On Linux and SteamOS, the Discord helper starts automatically when Rich Presence is enabled.

### Endless mode
- Vote to continue after victory, retaining progression.
- Enemy HP quadruples each loop.
- Enemy speed increases by 10% per loop.
- Enemies deal two hearts of damage.
- Halved gold rewards.
- Random equipment from all loot pools, without rerolls.
- Removed timed boss wipes.
- Protection buffs limited to three blocked hits per fight.
- Five seconds of invulnerability within seven seconds forces one second of vulnerability. Taking damage restores normal hit protection.
- **Endless mode debuffs** — Toggle half gold, the protection limit and invulnerability fatigue together. Turning them off disables achievements and unlocks. Enemy HP still quadruples.

### Statistics & calculations
- **DPS calculator** — Estimated damage changes for loot, gems, skills and potions.
- **Rotation optimizer** — Suggested attack patterns based on your build.
- Configurable simulation duration, target count, defensive usage and ally contributions.
- Character DPS displayed in inventory.
- **Support statistics** — Assist DPS, cooldown reduction, GCD reduction and hits blocked.
- Persistent round statistics and cumulative end-game results with run number and stacked potions.

### Quality of life
- **Continue Run** — Resume saved solo or multiplayer runs from safe checkpoints.
- Keyboard/controller normalization for seamless device switching.
- Improved held-button attacking that skips disabled abilities.
- Color-coded skin selection borders.
- Improved inventory layouts, chest navigation and shop selection.
- Numerous multiplayer synchronization and crash fixes.
- Rabbit+ title-screen branding.

### Testing tools
- **F8** — Solo or host-only debug menu for health, gold, levels, equipment, upgrades, rooms and game speed.
- **Ctrl+R** — Reload the previous checkpoint, including defeated runs.
- **Ctrl+End** — Jump to the victory screen.
- **; / F10** — DPS calculator settings.

## Controls

Use the **Rabbit+ gear above the training dummy** to view lobby settings. Guests can see changes as the host makes them. Only the host can set starting hearts (difficulty default or 1–10), game speed (50–200% in 10% steps), loot timers and other rules, or select **Restore Defaults**. **DPS and support stats** also controls access to the calculator menu.

The station shows whether achievements are enabled. Extra starting hearts, slower game speed or debug mode disable achievements and unlocks and damage the no-hit accessory. Joining late or reconnecting applies these restrictions only to the joining player.

| Action | Shortcut |
| --- | --- |
| Freeze or unfreeze | F solo · G online · R3 |
| Fade teammates | H · L3 |
| DPS and rotation settings | ; or F10 |
| Debug tools | F8 solo or host only · disables achievements |
