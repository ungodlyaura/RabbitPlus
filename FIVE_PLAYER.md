# Larger live parties in Rabbit+ 0.10.1

On the supported executable, Rabbit+ uses the native client table to size the active party. The tested build exposes 12 seats including the host. Everyone should run the same version. Check Join.log for the allocated width and Steam lobby member limit. Unknown executables retain the original layout.

## What changed

The native item system creates 19 rows even when playerLimit is higher. Rabbit+ expands all six row arrays together, reserves separate weapon, loot and potion rows per player and adjusts native row references in memory. The game file stays unchanged. The HUD distributes the bars across the screen and scales them for parties above four. Beyond four players, each extra player adds the same enemy health increment as the fourth player.

## Verification on 2026-12-31

- The isolated Deck host reported a Steam lobby capacity of 12 and playerLimit of 12.
- Generated network player slots exercised native spawning, item placement, inventory reads and combat with five and twelve characters. In the combined five-character test all five inventories contained Blood Vial after selecting it together, and the host reached the next battle with five players.
- The rendering probe applied 25% opacity to other characters and left the local character visible. Physical input was not exercised.
- PartyChecks covers 4, 5, 8 and 12 slots including row ownership, message handling, recovery, support scores and HUD spacing.

The generated slots shared a single running game. Independent Steam clients, network timing and every boss pattern still need multiplayer verification. The probe code is excluded from the release.
