# Rabbit+

A Rabbit & Steel mod for longer runs, bigger parties, and more control over your build.

[Download Rabbit+](https://github.com/ungodlyaura/RabbitPlus/releases/latest) · [Get Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II/releases/latest)

## Install

1. Download and run **Setup.exe** from the Reloaded-II release.
2. In Reloaded-II, select **Add Application** and open **RabbitSteel.exe**. To find it in Steam, right-click Rabbit & Steel and choose **Manage → Browse local files**.
3. Select Rabbit & Steel in Reloaded-II. Open **Download Mods** and install **RNSReloaded** with its dependencies.
4. Download the **RabbitPlus** ZIP from [GitHub Releases](https://github.com/ungodlyaura/RabbitPlus/releases/latest). Extract it into Reloaded-II’s **Mods** folder so you have `Mods/rabbitsteel.plus/ModConfig.json`.
5. Enable **RNSReloaded** and **Rabbit+** for Rabbit & Steel, then click **Launch Application**.

Everyone in co-op needs the same game and Rabbit+ versions. Use a **Friends Only** Steam lobby. For Discord presence on Linux or SteamOS, run `bash install-discord.sh` once from the installed mod folder.

## What changes

- **Shops** — Refresh your own stock for 15 gold. Freeze one gem or potion through refreshes and into the next shop. Matching potions stack under one icon. Carry up to two Evasion and three Winged Potions per player, with no shared three-potion limit.
- **Permanent potions** — Most potions last the run at double price. Golden, Quickening and Essence of Steel retain their original price and duration. Regeneration costs its normal price and expires after two heals.
- **Loot** — Start with ten random choices. Reroll once per chest, share the same pick with friends, and keep collecting equipment beyond six slots.
- **Co-op** — Spectate mid-fight, join afterward, catch up on missed loot, or reconnect with your character and gear. Edit Lobby offers 1–4 players or **Unlimited** by default (currently up to 12, experimental).
- **Continue Run** — Resume solo or co-op from a safe checkpoint.
- **Endless** — Vote to loop after victory. Each loop quadruples enemy HP and adds 10% enemy speed. Hits cost two hearts. Expect half gold, protection limits, random loot, no chest rerolls, and no timed boss wipes.
- **Stats** — Preview damage and assist DPS for gear, skills, and potions. Check your build in inventory and see support stats after fights and at run end.
- **Extras** — Fade teammates, hold attacks through disabled skills, identify skins by border color, and switch between keyboard and controller with **Normalize Input** in **Options → Keybinds**. Discord presence supports optional Steam invites.

## Controls

Walk up to the **Rabbit+** gear above the training dummy and use the same interact button as Trinkets. The host can change lobby rules or select **Restore Defaults**. Guests can view them. The station shows whether achievements are enabled.

**DPS and support stats** also controls access to the DPS menu. **Endless mode debuffs** combines half gold and the protection limits.

- **Loot timer** — None, instant (0), or 5–30 seconds in five-second steps. Unmade picks become random items. The timer never picks Reroll.
- **Game speed** — 50–200% in 10% steps.
- **Starting HP** — Use the difficulty default or choose 1–10 hearts.

Starting with host debug enabled, opening debug tools, slowing the game or raising starting HP above the difficulty default disables achievements and unlocks and damages the no-hit accessory for the run. Joining late or reconnecting applies those penalties only to the joining player. A HUD notice shows when rewards are disabled.

To choose how transparent teammates become, open **Options → Faded Allies**. This setting is personal.

| Action | Shortcut |
| --- | --- |
| Freeze or unfreeze | F solo · G online · R3 |
| Fade teammates | H · L3 |
| DPS and rotation settings | ; or F10 |
| Debug tools | F8 in solo or with host debug enabled for the host |
