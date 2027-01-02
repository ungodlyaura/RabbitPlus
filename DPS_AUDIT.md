# Rabbit+ DPS calculation audit

280 loot items · 16 potions · 14 classes · 56 base skills · 280 upgrades

Search by English name or game key. See [loot](#loot), [potions](#potions) and [skills](#skills).
The catalogue covers the installed level-zero English templates. The 56 Diamond descriptions contain only question marks. Empty and unknown slots, pickups and affinity selectors have no separate attack calculation.

## Reading the numbers

- For an offer, Rabbit+ reruns the whole rotation with the loot added or the gem replacing one slot. The displayed change is (new DPS − original DPS) × player level factor, rounded. Held loot uses the same comparison against removing one copy. Equipped skill tooltips use just that button plus applicable passives and loot.
- A trial sums the damage that fits in the fight and divides by seconds. The solver compares priority orders, skipped buttons, repeating patterns and adaptive decisions. It takes the best mean across eight deterministic trials for randomized kits and one for deterministic kits. This search can miss a better rotation.
- Direct power starts at hit damage × hit count. Flat bonuses apply per hit, then additive slot and global percentages, conditional multipliers and expected crit damage. Ordinary crit factor is 1 + clamp(30% + half bonus luck, 0%, 60%) × (75% + bonus crit damage). At baseline a 100-power hit contributes 122.5 expected damage. A forced crit uses 100%, a blocked crit uses zero. Procs use their own chance plus luck, capped at 100%.
- Timers use milliseconds internally. GCD is the shared action lock. CD is a separate cooldown. The hidden minimum between uses stays in force through resets, at least 300 ms for GCD skills and 700 ms for other skills. Event loot waits for its trigger and periodic loot starts ready unless delayed. A zero delta can come from an unused button or a missing partner effect.
- P, S, X and D mean Primary, Secondary, Special and Defensive. Charge tiers 1–4 increase damage by 50%, 100%, 150% and 200%. Warcry ×1.2, Super and Elegy ×1.3, Smite ×1.1, Astra ×1.15, Nova ×1.5, Vanish ×1.3, Ghost ×1.6, Flow ×1.7 on its slot. Haste multiplies the GCD by 0.8. Flash multiplies the next matching attack by 2.5, or 1.7 for CHR. Wavestrike doubles two attacks. Quickdraw sets three GCDs to 500 ms.
- Burn repeats damage if its delay fits. Poison, Spark and Decay use whole-second ticks over non-overlapping coverage per source. Bleed and Sap add damage per hit. Freeze cycles through 1–3 times status strength and Deep Freeze through 1–6. Ghostflame pays on application and expiry. Paint pays on expiry. Refreshing delays expiry. Random follow-up debuffs, Decay stacks, geometry, individual projectile timing and some secondary proc chains are omitted. Target scaling uses wording heuristics on direct power, so mixed-area attacks and status spread can differ.
- The model assumes hits land, favorable facing, range and stationary conditions, no incoming hits and unspent consumables. Some cooldown reductions, reset immunities and multi-stock refills are approximate, especially when combined. Ally support has a separate simulation. These are code estimates, not measurements in the game.
- Inputs come from DpsPreview.ReadAttack. A, B, C and D in formulas mean hitbox fields 17–20 in order. STR, hit count, status strength, duration and chance come from fields 4, 5, 8, 9 and 11. Stat rows 2–7 supply slot, loot and global bonuses. Rows 23 and 24 supply luck and crit bonuses. The game supplies loot numbers at runtime, so the loot table shows formulas rather than invented example values.

Regenerate from the repository root by setting RABBIT_DATA to the installed Data folder, RABBIT_GEMS to tests/GemOverrides.txt and RABBIT_AUDIT to DPS_AUDIT.md when running the Release test suite. Tests read the actual compiled rules plus reviewed notes from tests/AuditNotes.txt. Recheck the notes after rules or game data change.
## Loot

| Name and key | Personal DPS calculation and limits |
|---|---|
| Abyss Artifact `it_abyss_artifact` | D grants Super after delay A |
| Altair Dagger `it_altair_dagger` | S rolls area strike, +A per consecutive success capped at B |
| Amethyst Bracelet `it_amethyst_bracelet` | Power ×(1+A), breakage omitted |
| Angel's Halo `it_angels_halo` | Global stat and block manual D |
| Apple Plate `it_apple_plate` | D CD −A, spent loot reductions omitted |
| Aquamarine Bracelet `it_aquamarine_bracelet` | Missing periodic random buff |
| Artist Smock `it_artist_smock` | Missing expiry strike and debuff copy |
| Assassin's Knife `it_assassins_knife` | S rolls A extra blows |
| Ballroom Gown `it_ballroom_gown` | Luck stat |
| Battery Shield `it_battery_shield` | Every A counted hits reset D, ticks omitted |
| Battlemaiden Armor `it_battlemaiden_armor` | D resets cooldowns below A remaining |
| Beach Sandals `it_beach_sandals` | No movement, no ally grant |
| Black Wakizashi `it_black_wakizashi` | P rolls A extra blows |
| Blackbolt Ribbon `it_blackbolt_ribbon` | Every A counted hits add strike, ticks omitted |
| Blackhole Charm `it_blackhole_charm` | Cooldown use ≥A adds 1 + floor((CD−A)/B) strikes capped at C |
| Blacksteel Buckler `it_blacksteel_buckler` | D CD −B and Counter ×1.5 |
| Blackwing Staff `it_blackwing_staff` | P refreshes Curse ×1.1 |
| Bladed Cloak `it_bladed_cloak` | Crit damage stat |
| Blood Vial `it_blood_vial` | Sap per hit during opening duration |
| Bloodflower Brooch `it_bloodflower_brooch` | Every cast adds A hits against up to B targets |
| Bloodhound Greatsword `it_bloodhound_greatsword` | Periodic strike and Bleed |
| Bloody Bandage `it_bloody_bandage` | D refreshes Bleed |
| Blue Rose `it_blue_rose` | No future healing or experience |
| Bluebolt Staff `it_bluebolt_staff` | P refreshes Spark |
| Bolt Staff `it_bolt_staff` | X adds all-target strike |
| Book of Cheats `it_book_of_cheats` | Missing chaotic X outcomes |
| Boulder Shield `it_boulder_shield` | No damage from shield |
| Brightstorm Spear `it_brightstorm_spear` | Each P hit rolls all-target strike |
| Butterfly Hairpin `it_butterfly_hairpin` | Missing random buff |
| Butterfly Ocarina `it_butterfly_ocarina` | No healing credit |
| Calling Bell `it_calling_bell` | Periodic Ghostflame |
| Canary Charm `it_canary_charm` | Damage ×(1 + min(C,A+B × elapsed full CDs)) |
| Caramel Tea `it_caramel_tea` | Opening Elegy, remaining fights unknown |
| Caver's Cloak `it_cavers_cloak` | Invulnerability cuts running CDs by A |
| Chemist's Coat `it_chemists_coat` | D refreshes Poison |
| Chrome Shield `it_chrome_shield` | D grants Haste |
| Clay Rabbit `it_clay_rabbit` | Stationary Stillness ×1.3 through fight |
| Clockwork Tome `it_clockwork_tome` | X rolls Haste |
| Cloud Guard `it_cloud_guard` | No movement invulnerability |
| Coldsteel Shield `it_coldsteel_shield` | D adds multi-hit area strike and Freeze |
| Colorful Earrings `it_colorful_earrings` | Proc success adds strike, random debuff omitted |
| Comforting Coat `it_comforting_coat` | D adds one hit per non-potion source with CD |
| Compound Gloves `it_compound_gloves` | Each ability hit rolls Decay |
| Crane Katana `it_crane_katana` | No movement, no Flow-P |
| Crescentmoon Dagger `it_crescentmoon_dagger` | S adds strike when CD ready |
| Crowfeather Hairpin `it_crowfeather_hairpin` | X stat and roll X reset on modeled debuff |
| Crown of Love `it_crown_of_love` | Activation at longest CD adds area strike |
| Crown of Storms `it_crown_of_storms` | Proc success adds all-target strike |
| Crown of Swords `it_crown_of_swords` | Strike each A expected crit activations, fractional progress retained |
| Curse Talon `it_curse_talon` | S refreshes Curse ×1.1 |
| Cursed Candlestaff `it_cursed_candlestaff` | X power A per hit plus Ghostflame |
| Dark Wings `it_dark_wings` | CDs −A until consecutive same button |
| Darkcloud Necklace `it_darkcloud_necklace` | Loot damage stat |
| Darkcrystal Rose `it_darkcrystal_rose` | No HP, healing or future experience credit |
| Darkglass Spear `it_darkglass_spear` | P power = A × X CD seconds − S base, clamped to 0…B |
| Darkmage Charm `it_darkmage_charm` | X bonus B immediately, setup time omitted |
| Darkmagic Blade `it_darkmagic_blade` | Periodic area strike plus Curse ×1.1 |
| Darkstorm Knife `it_darkstorm_knife` | Each S hit rolls all-target strike |
| Daylight Sword `it_sun_sword` | Periodic strike, alternate P and S timer cuts using A. Transformed damage omitted |
| Deathcap Tome `it_deathcap_tome` | X refreshes Poison |
| Demon Horns `it_demon_horns` | Damage ×(1+A) until manual D |
| Desert Earrings `it_desert_earrings` | Missing random buff chain |
| Diamond Shield `it_diamond_shield` | No direct damage from shielding |
| Divine Mirror `it_divine_mirror` | Every A abilities add all-target strike |
| Dragonhead Spear `it_dragonhead_spear` | P stat, P CD +B |
| Drill Shield `it_drill_shield` | D adds strike after initial CD |
| Dynamite Staff `it_dynamite_staff` | X adds strike after initial CD |
| Eaglewing Charm `it_eaglewing_charm` | Add A flat per ability hit |
| Emerald Chestplate `it_emerald_chestplate` | No incoming hits |
| Eternity Flute `it_eternity_flute` | Periodic party Haste |
| Fairy Spear `it_fairy_spear` | P stat, movement ignored |
| Falconfeather Dagger `it_falconfeather_dagger` | No movement, no Flow-S |
| Fanciful Book `it_fanciful_book` | X stat, spent loot bonus omitted |
| Feathered Overcoat `it_feathered_overcoat` | D disabled, shield loss omitted |
| Firescale Corset `it_firescale_corset` | CDs −A until manual D |
| Firststrike Bracelet `it_firststrike_bracelet` | S grants ×3 next attack when ready |
| Flame Bow `it_flame_bow` | Periodic shot with Burn |
| Flamedancer Dagger `it_flamedancer_dagger` | S rolls Flash-P |
| Flamewalker Boots `it_flamewalker_boots` | GCDs −A until manual D |
| Floral Bow `it_floral_bow` | Periodic shot assuming stationary |
| Fossil Dagger `it_fossil_dagger` | S adds strike when ready |
| Frost Dagger `it_frost_dagger` | S applies Freeze |
| Frozen Staff `it_frozen_staff` | X applies Freeze |
| Garnet Staff `it_garnet_staff` | X stat and invulnerability on X |
| Gemini Necklace `it_gemini_necklace` | X or D rolls reset of that button |
| Ghost Spear `it_ghost_spear` | P power A per hit plus Ghostflame |
| Giant Paintbrush `it_giant_paintbrush` | P applies Paint |
| Giant Stone Club `it_giant_stone_club` | P stat and GCD +B |
| Glacier Spear `it_glacier_spear` | P applies Freeze |
| Gladiator Helmet `it_gladiator_helmet` | Sources with CD gain bonus A |
| Glittering Trumpet `it_glittering_trumpet` | Periodic Lucky |
| Golden Chime `it_golden_chime` | Every A D uses grant Elegy |
| Golden Katana `it_golden_katana` | P or S rolls multi-hit area strike |
| Golem's Claymore `it_golems_claymore` | Periodic area strike, shield ignored |
| Grandmaster Spear `it_grandmaster_spear` | P stat, X CD +B |
| Granite Greatsword `it_granite_greatsword` | Periodic area strike |
| Grasswoven Bracelet `it_grasswoven_bracelet` | No extra hit probability from size |
| Greatsword Pendant `it_greatsword_pendant` | Crit damage stat and force loot crits |
| Greysteel Shield `it_greysteel_shield` | No direct damage from protection |
| Handmade Charm `it_handmade_charm` | Periodic strike only, random debuff omitted |
| Haunted Gloves `it_haunted_gloves` | Base hit ≤A replaced by B after bonuses |
| Hawkfeather Fan `it_hawkfeather_fan` | Positive X CD −A |
| Heaven's Codex `it_heavens_codex` | X ×1.2 and reset, then Hell after A actions. Later phases use fixed 3 and 8 actions |
| Hell's Codex `it_hells_codex` | Block X and add 30 per hit, then Heaven after A actions. Later phases use fixed 8 and 3 actions |
| Hermes Bow `it_hermes_bow` | Periodic shot, movement reset omitted |
| Hexed Blindfold `it_hexed_blindfold` | GCD −A and block manual X |
| Hidden Blade `it_hidden_blade` | S forced crit after another button |
| Holy Greatsword `it_holy_greatsword` | Periodic strike then Smite |
| Hooked Staff `it_hooked_staff` | X forced crit with counted buff |
| Hydrous Blob `it_hydrous_blob` | S adds strike after initial CD |
| Icicle Earrings `it_icicle_earrings` | Proc success applies Deep Freeze |
| Iron Greaves `it_iron_grieves` | Standing still grants invulnerability and resets D after CD |
| Iron Pickaxe `it_iron_pickaxe` | Each P hit rolls strike if ready |
| Ivy Staff `it_ivy_staff` | P refreshes Poison |
| Jade Staff `it_jade_staff` | X grants Stillness ×1.3 through fight |
| Jester's Hat `it_jesters_hat` | Zero-power ability adds area strike |
| Kappa Shield `it_kappa_shield` | D CD −A and reset protection |
| Killing Note `it_killing_note` | X stat, radius loss ignored |
| Kunoichi Hood `it_kunoichi_hood` | Abilities add A and loot adds B per hit |
| Kyou No Omikuji `it_kyou_no_omikuji` | Global stat and disable chance procs |
| Lancer Gauntlets `it_lancer_gauntlets` | Global stat, P and S CD +B |
| Lapis Sword `it_lapis_sword` | S refreshes Spark |
| Large Anchor `it_large_anchor` | P grants Wavestrike when ready |
| Large Umbrella `it_large_umbrella` | D grants ally-only Wavestrike when ready |
| Leech Staff `it_leech_staff` | P refreshes Bleed |
| Lefthand Cast `it_lefthand_cast` | Global stat and block manual S |
| Lightning Bow `it_lightning_bow` | Periodic shot, proc success resets it |
| Lion Charm `it_lion_charm` | Cooldown activation adds strike |
| Lonesome Pendant `it_lonesome_pendant` | CDs ≥A become B |
| Lost Pendant `it_lost_pendant` | Proc success applies Decay |
| Lullaby Harp `it_lullaby_harp` | Periodic D reset, also assists allies |
| Maid Outfit `it_maid_outfit` | Invulnerability applies Ghostflame |
| Marble Clasp `it_marble_clasp` | Every A abilities grant Flash-S |
| Memory Greatsword `it_memory_greatsword` | Periodic area strike, S sets timer to A |
| Mermaid Scalemail `it_mermaid_scale` | CDs −A, positive cooldowns start at B |
| Meteor Staff `it_meteor_staff` | X applies Burn |
| Metronome Boots `it_haste_boots` | Set positive GCDs to A |
| Midsummer Dress `it_midsummer_dress` | No HP or speed credit |
| Mimick Rabbitfoot `it_mimick_rabbitfoot` | Luck stat |
| Miner's Headlamp `it_miners_headlamp` | Periodically cut other CDs by A after initial CD |
| Moon Pendant `it_moon_pendant` | X adds area strike when ready |
| Moss Shield `it_moss_shield` | D resets D when ready |
| Mountain Staff `it_mountain_staff` | X stat and GCD +B |
| Necronomicon `it_necronomicon` | X resets and charges X when ready |
| Nightgleam Sword `it_night_sword` | Periodic multi-hit strike, alternate S and P timer cuts using B. Transformed damage omitted |
| Nightguard Gloves `it_nightguard_gloves` | Highest base damage button gets bonus A |
| Nightingale Gown `it_nightingale_gown` | Periodic tier-4 X charge |
| Nightstar Grimoire `it_nightstar_grimoire` | Periodic all-target strike |
| Ninja Robe `it_ninja_robe` | Successful proc grants Vanish |
| Ninjutsu Scroll `it_ninjutsu_scroll` | X rolls A extra blows |
| Nova Crown `it_nova_crown` | X CD set to A, periodically reset and charge X |
| Obsidian Hairpin `it_obsidian_hairpin` | X stat and roll X reset on invulnerability |
| Obsidian Rod `it_obsidian_rod` | X power = A × total CD seconds capped at B |
| Occult Dagger `it_occult_dagger` | S stat, S CD +B |
| Old Bonnet `it_old_bonnet` | Single-hit power replaced by A |
| Onepiece Swimsuit `it_onepiece_swimsuit` | Proc success grants ally-only Flash-CHR |
| Oni Staff `it_oni_staff` | X stat, proc success sets X timer to B |
| Opal Necklace `it_opal_necklace` | D refreshes Curse ×1.1 |
| Ornamental Bell `it_ornamental_bell` | Periodic party Smite |
| Painter's Beret `it_painters_beret` | Global stat only, expiry explosion omitted |
| Pajama Hat `it_pajama_hat` | D and loot CDs −A |
| Palette Shield `it_palette_shield` | D adds strike and Paint |
| Performer's Shoes `it_performers_shoes` | Every A abilities grant Quickdraw |
| Peridot Rapier `it_peridot_rapier` | S stat and invulnerability when ready |
| Phantom Dagger `it_phantom_dagger` | S power A per hit plus Ghostflame |
| Phoenix Charm `it_phoenix_charm` | No death simulated |
| Pidgeon Bow `it_pidgeon_bow` | Periodic single strike |
| Pocketwatch `it_pocketwatch` | Positive GCD ≤A grants bonus B |
| Pointed Ring `it_pointed_ring` | Crit damage stat |
| Poisonfrog Charm `it_poisonfrog_charm` | Opening Poison |
| Polar Coat `it_polar_coat` | Invulnerability applies Deep Freeze |
| Purification Rod `it_purification_rod` | P grants Elegy when ready |
| Pyrite Earrings `it_pyrite_earrings` | Bonus A+B × damaging loot count |
| Quartz Shield `it_quartz_shield` | D CD +A, other positive CDs −B |
| Queen's Crown `it_queens_crown` | Luck +10 points at A gold, another 20 at B |
| Raiju Crown `it_raiju_crown` | Every A counted hits apply Spark, ticks omitted |
| Rainbow Cape `it_rainbow_cape` | Copies last other loot if cape is final kit entry |
| Raindrop Earrings `it_raindrop_earrings` | Periodic X reset window while stationary |
| Raven Grimoire `it_raven_grimoire` | X refreshes Curse ×1.1 |
| Raven's Dagger `it_ravens_dagger` | S stat, radius loss ignored |
| Reaper Cloak `it_reaper_cloak` | D adds A hits assuming favorable facing |
| Red Tanzaku `it_red_tanzaku` | Missing miracles |
| Redblack Ribbon `it_redblack_ribbon` | Global stat and roll D reset on modeled debuff |
| Reddragon Blade `it_reddragon_blade` | S applies Burn |
| Redwhite Ribbon `it_redwhite_ribbon` | Global stat and multiply compiled durations by 1+A, including some debuffs |
| Reflection Shield `it_reflection_shield` | Erasing ability grants Counter ×1.5 |
| Ribboned Staff `it_ribboned_staff` | X directly after S adds area strike |
| Righthand Cast `it_righthand_cast` | Global stat and block manual P |
| Robe of Dark `it_robe_of_dark` | Dark GCD −A and blocked procs, D switches to Light adding 15 luck points |
| Robe of Light `it_robe_of_light` | Light luck stat, D switches to Dark with −200 ms GCD and blocked procs |
| Rockdragon Mail `it_rockdragon_mail` | D grants ×1.4 while active |
| Rosered Leotard `it_rosered_leotard` | D grants Quickdraw |
| Royal Staff `it_royal_staff` | X bonus A × floor(gold/B) |
| Ruby Circlet `it_ruby_circlet` | X bonus A, breakage omitted |
| Ruins Sword `it_ruins_sword` | S stat and GCD +B |
| Rusted Greatsword `it_rusted_greatsword` | Periodic area strike and Wavestrike |
| Sacred Bow `it_sacred_bow` | Periodic shot, supported buff gains reset timer |
| Sacred Shield `it_sacred_shield` | Every A D uses grant Flash-X |
| Sacredstone Charm `it_sacredstone_charm` | Positive GCD ≥A grants bonus B |
| Saltwater Staff `it_saltwater_staff` | X grants ally-only Flash-CHR |
| Sand Shovel `it_sand_shovel` | S grants ally-only Flash-CHR when ready |
| Sandpriestess Spear `it_sandpriestess_spear` | P rolls Flash-S |
| Sapphire Violin `it_sapphire_violin` | Periodic Elegy after initial CD, breakage omitted |
| Sawtooth Cleaver `it_sawtooth_cleaver` | P stat, radius loss ignored |
| Seashell Shield `it_seashell_shield` | Resample D CD between A and B |
| Sewing Sword `it_sewing_sword` | S applies Paint |
| Shadow Bracelet `it_shadow_bracelet` | Add A flat per hit for multi-hit sources |
| Sharpedged Shield `it_sharpedged_shield` | Crit stat and D triggers B guaranteed crit hits |
| Shield of Smiles `it_shield_of_smiles` | Missing random buff |
| Shinobi Tabi `it_shinobi_tabi` | Periodic Vanish and X reset after initial CD |
| Shinsoku Katana `it_shinsoku_katana` | P rolls to replace active GCD with A |
| Shockwave Tome `it_shockwave_tome` | X refreshes Spark |
| Shrinemaiden's Kosode `it_shrinemaidens_kosode` | Add A bonus during a counted buff |
| Silver Coin `it_silver_coin` | Pickup gold only feeds later snapshots |
| Sketchbook `it_sketchbook` | X applies Paint |
| Sleeping Greatbow `it_sleeping_greatbow` | Periodic single strike |
| Smoke Shield `it_smoke_shield` | D grants Ghost when ready after B, S preserves stealth |
| Snakefang Dagger `it_snakefang_dagger` | S refreshes Poison |
| Sniper's Eyeglasses `it_snipers_eyeglasses` | Global bonus A assuming distance |
| Snow Boots `it_snow_boots` | Freeze every second after A |
| Spark of Determination `it_spark_of_determination` | Each ability rolls reset of longest remaining timer |
| Sparrow Feather `it_sparrow_feather` | P or S adds all-target strike |
| Spear of Rains `it_rain_spear` | Alternate every A casts between X adding strike and P cutting X by B or 2s |
| Spear of Remorse `it_spear_of_remorse` | Attack grants Flash-P when ready, D sets timer to A |
| Spear of Winds `it_wind_spear` | Alternate every A casts between P cutting X by B and X adding 150 |
| Spiderbite Bow `it_spiderbite_bow` | Periodic shot plus Poison |
| Spiked Shield `it_spiked_shield` | Erasing ability adds area strike, loot erasures omitted |
| Spinning Chakram `it_spinning_chakram` | Every A abilities add B hits |
| Springloaded Scythe `it_springloaded_scythe` | P forced crit after another button |
| Staff of Sorrow `it_staff_of_sorrow` | Attack resets X and grants Flash-X when ready, P sets timer to A |
| Starry Cloak `it_starry_cloak` | D CD set to A |
| Staticshock Earrings `it_staticshock_earrings` | Every A counted hits add strike, ticks omitted |
| Stirring Spoon `it_stirring_spoon` | S ×(1+A) in even CD intervals, starting active |
| Stonebreaker Staff `it_stonebreaker_staff` | X CD +A plus X stat |
| Stoneplate Armor `it_stoneplate_armor` | +20% damage until end under no-hit assumption |
| Storm Petticoat `it_storm_petticoat` | Invulnerability adds all-target strike |
| Stormdance Gown `it_stormdance_gown` | Every A counted hits grant invulnerability, ticks omitted |
| Straw Hat `it_straw_hat` | Add 30 luck points with supported buff |
| Strawberry Cake `it_strawberry_cake` | Bonus B × C, assumes full charges |
| Strongman's Bar `it_strongmans_bar` | P directly after S adds area strike |
| Stuffed Rabbit `it_stuffed_rabbit` | X stat, X grants invulnerability after initial CD |
| Sun Pendant `it_sun_pendant` | Every A abilities reset X and grant Flash-X |
| Sunflower Crown `it_sunflower_crown` | No graze or HP credit |
| Sweet Taffy `it_sweet_taffy` | Opening strike, no crit, remaining fights unknown |
| Tactician Rod `it_tactician_rod` | X stat, S CD +B |
| Talon Charm `it_talon_charm` | No movement strikes |
| Teacher Knife `it_teacher_knife` | S stat, P CD +B |
| Thief's Coat `it_thiefs_coat` | X grants Vanish when ready |
| Throwing Dagger `it_throwing_dagger` | Periodic shot, X resets timer |
| Thunderclap Gloves `it_thunderclap_gloves` | Each ability rolls all-target strike |
| Tidal Greatsword `it_tidal_greatsword` | Periodic area strike on longest other CD |
| Timemage Cap `it_timemage_cap` | Positive CDs ≤A become B |
| Timespace Dagger `it_timespace_dagger` | S power = A × combined X and D CD seconds capped at B |
| Timewarp Wand `it_timewarp_wand` | S rolls Haste |
| Tiny Fork `it_tiny_fork` | P ×(1+A) in odd CD intervals |
| Tiny Hourglass `it_tiny_hourglass` | Periodic strike × activation number, no crit |
| Tiny Wings `it_tiny_wings` | Speed only |
| Topaz Charm `it_topaz_charm` | No future gold modeled |
| Tornado Staff `it_tornado_staff` | No movement, no Flow-X |
| Tough Gauntlet `it_tough_gauntlet` | Global stat, positive GCDs +B |
| Trick Shield `it_trick_shield` | D directly after S adds area strike |
| Twinstar Earrings `it_twinstar_earrings` | P and S GCD set to A plus slot stats |
| Unsacred Pendant `it_unsacred_pendant` | Global stat and disallow consecutive same button |
| Usagi Kamen `it_usagi_kamen` | Missing random buff |
| Vampiric Dagger `it_vampiric_dagger` | S refreshes Bleed |
| Vanilla Wafers `it_vanilla_wafers` | No healing or future gold credit |
| Vega Spear `it_vega_spear` | P stat, P CD +B, proc success resets P |
| Venom Hood `it_venom_hood` | Abilities +A per hit and tick or Bleed strength +B |
| Volcano Spear `it_volcano_spear` | P applies Burn |
| Vorpal Dao `it_vorpal_dao` | S grants Flow-S when ready, tests repeated S |
| Waterfall Polearm `it_waterfall_polearm` | P grants Flow-P when ready |
| Watermage Pendant `it_watermage_pendant` | Periodic Flow-X while stationary |
| Whiteflame Staff `it_whiteflame_staff` | Every A X uses grant Flash-P |
| Whitewing Bracelet `it_whitewing_bracelet` | First damaging button adds A per hit for fight |
| Windbite Dagger `it_windbite_dagger` | S GCD set to A and S penalty from stat or −B |
| Winged Cap `it_winged_cap` | No damage from speed |
| Winter Hat `it_winter_hat` | Each hit with positive GCD ≤A applies Freeze |
| Witch's Cloak `it_witchs_cloak` | S stat plus A bonus to damaging debuffs |
| Wolf Hood `it_wolf_hood` | P adds strike when ready assuming favorable facing |
| Youkai Bracelet `it_youkai_bracelet` | Add A per hit until first proc, debuff bonus omitted |

## Potions

| Name and key | Personal DPS calculation and limits |
|---|---|
| Darkness Potion `pt_night` | One strike in classic rules. Permanent damage bonus applies after 40 seconds |
| Essence of Spell `pt_special` | X damage stat |
| Essence of Steel `pt_shield` | Invulnerability duration only |
| Essence of Strength `pt_primary` | P damage stat |
| Essence of Wit `pt_secondary` | S damage stat |
| Evasion Potion `pt_evade` | No incoming hits |
| Experimental Potion `pt_experiment` | Disable crits. Other variance already omitted |
| Fire Potion `pt_fire` | One strike after CD in classic rules. Permanent party max-HP damage excluded from fixed DPS |
| Golden Potion `pt_gold` | No future gold credit |
| Longarm Potion `pt_range` | No hit probability adjustment |
| Luck Potion `pt_luck` | Luck stat, halved per extra permanent copy |
| Quickening Potion `pt_time` | Special and Defensive cooldown reduction, halved per extra permanent copy |
| Regeneration Potion `pt_regen` | Healing only |
| Swifthand Potion `pt_haste` | Positive GCDs ×(1−A) |
| Vitality Potion `pt_maxhp` | HP only |
| Winged Potion `pt_charspeed` | Speed only |

## Skills

The example is a 60-second solo fight with one target, Defensive enabled, no loot, and level factor 1. Base rows give the full class DPS. Gem rows give the difference from that base. Power is the compiled direct amount before in-combat modifiers. A passive or unavailable move may retain a power value that only a separate trigger can use. GCD and CD are in seconds. The fixture inherits missing fields from the base, so generated game values may differ.

### ancient

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Strike Command `mv_ancient_0` | 140 | 1.2 / 0 | 236.8 | Primary |
| Emerald Strike Command `mv_ancient_0_emerald` | 70 | 1.2 / 0 | +22.7 | Primary · Secondary +40% · Special +40% |
| Garnet Strike Command `mv_ancient_0_garnet` | 180 | 1.2 / 0 | +46.0 | Primary · base proc 30 % · refill Secondary |
| Opal Strike Command `mv_ancient_0_opal` | 160 | 1.2 / 0 | +34.3 | Primary · X CD −A per P · A/B/C/D = 1000/0/0/0 |
| Ruby Strike Command `mv_ancient_0_ruby` | 140 | 1.2 / 0 | +51.5 | Primary · Hits A times after another button · A/B/C/D = 2/0/0/0 |
| Sapphire Strike Command `mv_ancient_0_sapphire` | 140 | 0.7 / 0 | +58.0 | Primary |
| March Command `mv_ancient_1` | 240 | 1.2 / 6 | 236.8 | Secondary · capacity 2 · X cooldown −4s |
| Emerald March Command `mv_ancient_1_emerald` | 280 | 0 / 6 | +78.4 | Secondary · automatic · capacity 2 |
| Garnet March Command `mv_ancient_1_garnet` | 240 | 1.2 / 6 | +41.4 | Secondary · capacity 2 · base proc 50 % · reset Special |
| Opal March Command `mv_ancient_1_opal` | 290 | 1.2 / 6 | +41.0 | Secondary · capacity 2 · X cooldown −6s |
| Ruby March Command `mv_ancient_1_ruby` | 450 | 1.2 / 20 | +71.9 | Secondary · capacity 2 · X cooldown −4s · Tier-2 S on invulnerability · A/B/C/D = 2/4000/0/0 |
| Sapphire March Command `mv_ancient_1_sapphire` | 240 | 1.2 / 6 | +13.9 | Secondary · capacity 3 · X cooldown −4s · Partial stock recharge approximated as one · A/B/C/D = 3/4000/2/0 |
| Abyssal Call `mv_ancient_2` | 720 | 1.2 / 20 | 236.8 | Special · wait 20s |
| Emerald Abyssal Call `mv_ancient_2_emerald` | 720 | 0 / 16 | +43.7 | Special · automatic · wait 16s |
| Garnet Abyssal Call `mv_ancient_2_garnet` | 960 | 1.2 / 20 | +24.5 | Special · wait 20s · Random ally buff omitted · A/B/C/D = 4/0/0/0 |
| Opal Abyssal Call `mv_ancient_2_opal` | 720 | 1.2 / 20 | +14.7 | Special · wait 20s · Add B × base power per previous use up to C · A/B/C/D = 4/0.1/20/0 |
| Ruby Abyssal Call `mv_ancient_2_ruby` | 1520 | 1.2 / 28 | +53.5 | Special · wait 28s |
| Sapphire Abyssal Call `mv_ancient_2_sapphire` | 480 | 1.2 / 20 | -17.6 | Special · Only after S · A/B/C/D = 4/0/0/0 |
| Protect Command `mv_ancient_3` | 0 | 0 / 10 | 236.8 | Defensive · refill Secondary · invulnerability trigger |
| Emerald Protect Command `mv_ancient_3_emerald` | 0 | 0 / 4 | +42.1 | Defensive · refill Secondary · X inherits invulnerability and erasure |
| Garnet Protect Command `mv_ancient_3_garnet` | 200 | 0 / 10 | +43.3 | Defensive · base proc 30 % · self reset · refill Secondary · invulnerability trigger |
| Opal Protect Command `mv_ancient_3_opal` | 0 | 0 / 10 | +18.0 | Defensive · reset protection · refill Secondary · invulnerability trigger · Other CDs −A · A/B/C/D = 3000/0/0/0 |
| Ruby Protect Command `mv_ancient_3_ruby` | 0 | 0 / 10 | +32.7 | Defensive · invulnerability trigger · All +20% |
| Sapphire Protect Command `mv_ancient_3_sapphire` | 0 | 0 / 6 | +20.0 | Defensive · refill Secondary · invulnerability trigger |

### assassin

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Swift Cut `mv_assassin_0` | 200 | 1.2 / 0 | 244.8 | Primary · base proc 15 % · reset Defensive |
| Emerald Swift Cut `mv_assassin_0_emerald` | 200 | 1.2 / 0 | +28.0 | Primary · base proc 15 % · reset Defensive · Preserves Vanish and charges on supported ability buffs · A/B/C/D = 2/0/0/0 |
| Garnet Swift Cut `mv_assassin_0_garnet` | 200 | 1.2 / 0 | +10.3 | Primary · base proc 15 % · reset Defensive · Luck +10% |
| Opal Swift Cut `mv_assassin_0_opal` | 240 | 1.2 / 0 | +51.1 | Primary · base proc 50 % · reset Special |
| Ruby Swift Cut `mv_assassin_0_ruby` | 250 | 1.7 / 0 | +33.4 | Primary · base proc 15 % · reset Defensive · Tier-2 P on D · A/B/C/D = 2/0/0/0 |
| Sapphire Swift Cut `mv_assassin_0_sapphire` | 280 | 1.2 / 0 | +66.6 | Primary · base proc 15 % · reset Defensive |
| Knife Juggle `mv_assassin_1` | 150 | 1.2 / 0 | 244.8 | Secondary · reset Defensive near expiry |
| Emerald Knife Juggle `mv_assassin_1_emerald` | 0 | 1.2 / 25 | +38.1 | Secondary · no manual cast · reset protection · +A per hit, incoming reaction omitted · A/B/C/D = 20/5/0/0 |
| Garnet Knife Juggle `mv_assassin_1_garnet` | 0 | 0.8 / 5 | +14.9 | Secondary · reset Special · Also resets D · A/B/C/D = 3/5000/0/0 |
| Opal Knife Juggle `mv_assassin_1_opal` | 100 | 1.2 / 0 | +42.4 | Secondary · no manual cast · reset Defensive near expiry · Bonus when cooldown fires, reset D near expiry · A/B/C/D = 2/5000/0/0 |
| Ruby Knife Juggle `mv_assassin_1_ruby` | 550 | 0 / 12 | +60.6 | Secondary · reset Defensive |
| Sapphire Knife Juggle `mv_assassin_1_sapphire` | 180 | 0 / 0 | +30.3 | Secondary · automatic · reset Defensive near expiry · Trigger every C hits · A/B/C/D = 3/5000/10/0 |
| Assassinate `mv_assassin_2` | 325 | 1.2 / 6 | 244.8 | Special · capacity 2 · backstab +30% included |
| Emerald Assassinate `mv_assassin_2_emerald` | 450 | 1.2 / 6 | +36.1 | Special · capacity 2 · backstab +200% included · Backstab included, preserves stealth · A/B/C/D = 2/0/0/0 |
| Garnet Assassinate `mv_assassin_2_garnet` | 364 | 1.2 / 6 | +48.1 | Special · capacity 2 · base proc 50 % · self reset · backstab +30% included |
| Opal Assassinate `mv_assassin_2_opal` | 780 | 1.2 / 10 | +47.8 | Special · blocks chance procs · backstab +30% included |
| Ruby Assassinate `mv_assassin_2_ruby` | 320 | 1.2 / 6 | +75.8 | Special · capacity 2 · Burn after 3s |
| Sapphire Assassinate `mv_assassin_2_sapphire` | 481 | 1.2 / 6 | +37.5 | Special · capacity 2 · backstab +30% included |
| Shadowstep `mv_assassin_3` | 0 | 0 / 12 | 244.8 | Defensive · VANISH · 3s status · invulnerability trigger · erase trigger |
| Emerald Shadowstep `mv_assassin_3_emerald` | 0 | 0 / 12 | +12.6 | Defensive · GHOST · 3s status · invulnerability trigger · erase trigger |
| Garnet Shadowstep `mv_assassin_3_garnet` | 0 | 0 / 12 | +2.0 | Defensive · base proc 30 % · self reset · VANISH · 3s status · invulnerability trigger · erase trigger |
| Opal Shadowstep `mv_assassin_3_opal` | 250 | 0 / 12 | +44.7 | Defensive · VANISH · 3s status · invulnerability trigger · erase trigger · Copies X base damage |
| Ruby Shadowstep `mv_assassin_3_ruby` | 0 | 0 / 12 | +38.6 | Defensive · tier 2 ×1 to Special · invulnerability trigger · erase trigger |
| Sapphire Shadowstep `mv_assassin_3_sapphire` | 0 | 0 / 7 | +0.7 | Defensive · reset protection · VANISH · 3s status · invulnerability trigger · erase trigger |

### bruiser

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Flame Hook `mv_bruiser_0` | 170 | 1.6 / 0 | 225.6 | Primary |
| Emerald Flame Hook `mv_bruiser_0_emerald` | 1000 | 2.5 / 6 | +108.8 | Primary |
| Garnet Flame Hook `mv_bruiser_0_garnet` | 200 | 1.6 / 0 | +91.1 | Primary · base proc 30 % · reset Special · Reset only when charged · A/B/C/D = 4/0/0/0 |
| Opal Flame Hook `mv_bruiser_0_opal` | 190 | 1.6 / 0 | +84.4 | Primary · Charged GCD becomes B · A/B/C/D = 4/500/0/0 |
| Ruby Flame Hook `mv_bruiser_0_ruby` | 230 | 2.4 / 0 | +34.7 | Primary |
| Sapphire Flame Hook `mv_bruiser_0_sapphire` | 260 | 1.6 / 0 | +103.1 | Primary |
| Quick Jab `mv_bruiser_1` | 140 | 1 / 0 | 225.6 | Secondary · base proc 30 % · tier 1 ×1 to Primary |
| Emerald Quick Jab `mv_bruiser_1_emerald` | 140 | 0.8 / 0 | +72.7 | Secondary · no manual cast · Positive skill GCDs set to A · A/B/C/D = 800/0/0/0 |
| Garnet Quick Jab `mv_bruiser_1_garnet` | 180 | 1 / 0 | +55.3 | Secondary · tier 2 ×1 to Primary |
| Opal Quick Jab `mv_bruiser_1_opal` | 160 | 1 / 0 | +6.6 | Secondary · base proc 30 % · tier 1 ×1 to Primary · Other CDs −B · A/B/C/D = 2/500/0/0 |
| Ruby Quick Jab `mv_bruiser_1_ruby` | 100 | 2 / 4 | +77.3 | Secondary · tier 1 ×1 to Primary · BERSERK · 5s status |
| Sapphire Quick Jab `mv_bruiser_1_sapphire` | 210 | 1 / 0 | +37.6 | Secondary · base proc 30 % · tier 1 ×1 to Primary |
| Fury `mv_bruiser_2` | 100 | 1.2 / 12 | 225.6 | Special · tier 1 ×2 to Primary · BERSERK · 5s status |
| Emerald Fury `mv_bruiser_2_emerald` | 100 | 1.2 / 25 | +40.0 | Special · wait 25s · reset protection · ABYSSRAGE · 25s status · ×1.2 and 800 ms GCD · A/B/C/D = 2/0/0/0 |
| Garnet Fury `mv_bruiser_2_garnet` | 400 | 1.2 / 12 | +63.2 | Special · base proc 40 % · self reset · tier 1 ×2 to Primary · BERSERK · 5s status |
| Opal Fury `mv_bruiser_2_opal` | 100 | 1.2 / 15 | +28.7 | Special · tier 1 ×2 to Primary · BERSERK · 10s status |
| Ruby Fury `mv_bruiser_2_ruby` | 250 | 1.2 / 12 | +62.1 | Special · tier 2 ×4 to Primary · BERSERK · 5s status |
| Sapphire Fury `mv_bruiser_2_sapphire` | 200 | 1.2 / 7 | +55.1 | Special · tier 1 ×2 to Primary · BERSERK · 5s status |
| Footwork `mv_bruiser_3` | 0 | 0 / 8 | 225.6 | Defensive · capacity 2 · tier 1 ×1 to Primary · invulnerability trigger · erase trigger |
| Emerald Footwork `mv_bruiser_3_emerald` | 0 | 0 / 12 | +31.6 | Defensive · capacity 2 · invulnerability trigger · erase trigger · All +20% |
| Garnet Footwork `mv_bruiser_3_garnet` | 0 | 0 / 8 | +40.6 | Defensive · capacity 2 · base proc 50 % · reset Special · tier 1 ×1 to Primary · invulnerability trigger · erase trigger |
| Opal Footwork `mv_bruiser_3_opal` | 0 | 0 / 18 | -1.5 | Defensive · capacity 4 · tier 1 ×1 to Primary · invulnerability trigger · erase trigger |
| Ruby Footwork `mv_bruiser_3_ruby` | 0 | 0 / 12 | +32.8 | Defensive · tier 1 ×2 to Primary · BERSERK · 5s status · invulnerability trigger · erase trigger |
| Sapphire Footwork `mv_bruiser_3_sapphire` | 0 | 0 / 3 | +6.5 | Defensive · tier 1 ×1 to Primary · invulnerability trigger · erase trigger |

### dancer

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Twirling Rose `mv_dancer_0` | 120 | 1.2 / 0 | 232.5 | Primary · tier 1 ×2 to Secondary |
| Emerald Twirling Rose `mv_dancer_0_emerald` | 420 | 1.2 / 0 | +49.4 | Primary · tier 1 ×4 to Secondary · only after X |
| Garnet Twirling Rose `mv_dancer_0_garnet` | 120 | 1.2 / 0 | +30.2 | Primary · base proc 50 % · tier 1 ×2 to Secondary · Roll one extra hit · A/B/C/D = 2/2/0/0 |
| Opal Twirling Rose `mv_dancer_0_opal` | 0 | 1.2 / 0 | +10.0 | Primary · tier 1 ×4 to Secondary · Also tier-2 X · A/B/C/D = 2/4/0/0 |
| Ruby Twirling Rose `mv_dancer_0_ruby` | 120 | 0 / 4 | +48.0 | Primary · tier 1 ×2 to Secondary |
| Sapphire Twirling Rose `mv_dancer_0_sapphire` | 150 | 1.2 / 0 | +24.6 | Primary · tier 1 ×2 to Secondary |
| Falling Petal `mv_dancer_1` | 100 | 1.2 / 0 | 232.5 | Secondary · tier 1 ×2 to Primary |
| Emerald Falling Petal `mv_dancer_1_emerald` | 100 | 0 / 4 | +67.5 | Secondary · automatic · tier 1 ×4 to Primary |
| Garnet Falling Petal `mv_dancer_1_garnet` | 100 | 1.2 / 0 | +11.9 | Secondary · base proc 40 % · tier 1 ×2 to Primary · Charged S rolls D reset · A/B/C/D = 2/2/0/0 |
| Opal Falling Petal `mv_dancer_1_opal` | 140 | 1.2 / 0 | +55.9 | Secondary · tier 1 ×2 to Primary · Charged S resets X · A/B/C/D = 2/2/2/0 |
| Ruby Falling Petal `mv_dancer_1_ruby` | 120 | 1.2 / 0 | +28.2 | Secondary · tier 1 ×2 to Primary · One extra hit per counted buff up to C · A/B/C/D = 2/2/5/0 |
| Sapphire Falling Petal `mv_dancer_1_sapphire` | 120 | 1.2 / 0 | +51.2 | Secondary · base proc 40 % · tier 1 ×2 to Primary · Roll C extra hits · A/B/C/D = 2/2/2/0 |
| Lily Blossom `mv_dancer_2` | 350 | 1.2 / 8 | 232.5 | Special · base proc 30 % · reset via P/S |
| Emerald Lily Blossom `mv_dancer_2_emerald` | 450 | 1.2 / 99 | +21.2 | Special · base proc 30 % · reset via P/S |
| Garnet Lily Blossom `mv_dancer_2_garnet` | 400 | 1.2 / 8 | +40.5 | Special · base proc 50 % · reset via P/S |
| Opal Lily Blossom `mv_dancer_2_opal` | 400 | 1.2 / 4 | +24.8 | Special · blocks chance procs |
| Ruby Lily Blossom `mv_dancer_2_ruby` | 350 | 1.2 / 8 | +89.5 | Special · base proc 30 % · reset via P/S · Burn after 3s |
| Sapphire Lily Blossom `mv_dancer_2_sapphire` | 320 | 0.8 / 0 | +45.5 | Special · capacity 5 · base proc 30 % · reset via P/S · Start empty, P/S proc grants A…B stock · A/B/C/D = 1/3/0/0 |
| Golden Grace `mv_dancer_3` | 0 | 0 / 15 | 232.5 | Defensive · WARCRY · 5s status · invulnerability trigger · erase trigger |
| Emerald Golden Grace `mv_dancer_3_emerald` | 0 | 0 / 15 | +6.6 | Defensive · invulnerability trigger · erase trigger · All abilities +A · A/B/C/D = 0.1/0/0/0 |
| Garnet Golden Grace `mv_dancer_3_garnet` | 0 | 0 / 18 | +22.5 | Defensive · reset protection · LUCKY · 5s status · invulnerability trigger · erase trigger |
| Opal Golden Grace `mv_dancer_3_opal` | 0 | 0 / 15 | +24.9 | Defensive · WARCRY · Haste · 5s status · invulnerability trigger · erase trigger |
| Ruby Golden Grace `mv_dancer_3_ruby` | 0 | 0 / 15 | +14.4 | Defensive · reset protection · WARCRY · 10s status · invulnerability trigger · erase trigger |
| Sapphire Golden Grace `mv_dancer_3_sapphire` | 0 | 0 / 15 | +6.7 | Defensive · WARCRY · Vanish · 5s status · invulnerability trigger · erase trigger |

### defender

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Spear Thrust `mv_defender_0` | 150 | 1.2 / 0 | 224.4 | Primary · tier 1 ×1 to Secondary |
| Emerald Spear Thrust `mv_defender_0_emerald` | 640 | 2.5 / 5 | +95.6 | Primary · tier 1 ×2 to Secondary · Extra D-field X progress · A/B/C/D = 8/2/0/3 |
| Garnet Spear Thrust `mv_defender_0_garnet` | 180 | 1.2 / 0 | +31.6 | Primary · tier 2 ×1 to Secondary |
| Opal Spear Thrust `mv_defender_0_opal` | 180 | 1.2 / 0 | +113.0 | Primary · tier 1 ×1 to Secondary · X grants tier-4 P · A/B/C/D = 3/1/0/0 |
| Ruby Spear Thrust `mv_defender_0_ruby` | 700 | 1.8 / 4 | +113.4 | Primary · tier 1 ×2 to Secondary · No X progress · A/B/C/D = 1/2/0/0 |
| Sapphire Spear Thrust `mv_defender_0_sapphire` | 250 | 1.2 / 0 | +52.7 | Primary · tier 1 ×1 to Secondary |
| Lat Holy `mv_defender_1` | 130 | 1.2 / 0 | 224.4 | Secondary |
| Emerald Lat Holy `mv_defender_1_emerald` | 180 | 0 / 4 | +56.1 | Secondary · automatic |
| Garnet Lat Holy `mv_defender_1_garnet` | 170 | 1.2 / 0 | +68.2 | Secondary · base proc 20 % · Charged proc restores and tier-2 charges X |
| Opal Lat Holy `mv_defender_1_opal` | 190 | 1.2 / 0 | +29.4 | Secondary · Half X base damage |
| Ruby Lat Holy `mv_defender_1_ruby` | 130 | 1.6 / 0 | -14.7 | Secondary · capacity 2 · X counter +B, own use gate omitted |
| Sapphire Lat Holy `mv_defender_1_sapphire` | 0 | 0.5 / 0 | +23.9 | Secondary · X counter +A · A/B/C/D = 2/0/0/0 |
| Novi Holy `mv_defender_2` | 380 | 1.5 / 0 | 224.4 | Special · capacity 5 · gain 2 per 5 other casts · erase trigger |
| Emerald Novi Holy `mv_defender_2_emerald` | 1440 | 1.8 / 0 | +48.2 | Special · gain 1 per 10 other casts · erase trigger |
| Garnet Novi Holy `mv_defender_2_garnet` | 430 | 1.5 / 0 | +45.3 | Special · capacity 5 · base proc 50 % · gain 2 per 5 other casts · erase trigger · Roll to refund a use · A/B/C/D = 2/5/0/0 |
| Opal Novi Holy `mv_defender_2_opal` | 680 | 1.5 / 10 | +20.7 | Special · capacity 2 · erase trigger |
| Ruby Novi Holy `mv_defender_2_ruby` | 700 | 1.5 / 0 | +52.4 | Special · capacity 5 · gain 2 per 7 other casts · invulnerability trigger · erase trigger |
| Sapphire Novi Holy `mv_defender_2_sapphire` | 440 | 0 / 0 | +68.5 | Special · automatic · capacity 5 · erase trigger · Trigger every B other actions · A/B/C/D = 2/4/0/0 |
| Roll & Phalanx `mv_defender_3` | 0 | 0 / 15 | 224.4 | Defensive · invulnerability trigger |
| Emerald Roll & Phalanx `mv_defender_3_emerald` | 0 | 0 / 40 | +4.7 | Defensive · capacity 4 · reset protection · invulnerability trigger |
| Garnet Roll & Phalanx `mv_defender_3_garnet` | 0 | 0 / 20 | +37.2 | Defensive · invulnerability trigger · Restore B X uses and grant C charges · A/B/C/D = 500/2/2/0 |
| Opal Roll & Phalanx `mv_defender_3_opal` | 0 | 0 / 15 | +47.3 | Defensive · HASTE · 8s status · invulnerability trigger · X counter +B · A/B/C/D = 500/5/0/0 |
| Ruby Roll & Phalanx `mv_defender_3_ruby` | 0 | 0 / 15 | +37.6 | Defensive · invulnerability trigger · Primary +50% · X counter +B · A/B/C/D = 0.5/2/0/0 |
| Sapphire Roll & Phalanx `mv_defender_3_sapphire` | 0 | 0 / 10 | +13.9 | Defensive · invulnerability trigger · X counter +B · A/B/C/D = 500/2/0/0 |

### druid

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Dimi Life `mv_druid_0` | 120 | 1.5 / 0 | 241.8 | Primary |
| Emerald Dimi Life `mv_druid_0_emerald` | 240 | 1.5 / 0 | +66.2 | Primary · Assumes distant target · A/B/C/D = 3/2/0/600 |
| Garnet Dimi Life `mv_druid_0_garnet` | 120 | 1.5 / 0 | +52.1 | Primary · base proc 50 % · Two extra-hit rolls · A/B/C/D = 0.25/0/0/0 |
| Opal Dimi Life `mv_druid_0_opal` | 120 | 1.5 / 0 | +39.0 | Primary · X CD −A · A/B/C/D = 2000/0/0/0 |
| Ruby Dimi Life `mv_druid_0_ruby` | 500 | 2.8 / 0 | +78.5 | Primary · invulnerability trigger |
| Sapphire Dimi Life `mv_druid_0_sapphire` | 90 | 1.5 / 0 | +14.7 | Primary · Also fires on other abilities |
| Lat Life `mv_druid_1` | 720 | 1.5 / 0 | 241.8 | Secondary · prorate over 12s · one field |
| Emerald Lat Life `mv_druid_1_emerald` | 40 | 1.5 / 0 | +1.4 | Secondary · 80/s · 10s status |
| Garnet Lat Life `mv_druid_1_garnet` | 840 | 1.5 / 0 | +11.6 | Secondary · prorate over 12s · one field |
| Opal Lat Life `mv_druid_1_opal` | 850 | 1.5 / 7 | +51.2 | Secondary · prorate over 15s |
| Ruby Lat Life `mv_druid_1_ruby` | 900 | 1.5 / 0 | +38.0 | Secondary · One ball, only credit if B delay fits · A/B/C/D = 1/8000/0/0 |
| Sapphire Lat Life `mv_druid_1_sapphire` | 840 | 1.5 / 0 | +82.5 | Secondary · prorate over 6s · one field |
| Summon Spirit `mv_druid_2` | 680 | 1.5 / 7 | 241.8 | Special · prorate over 12s |
| Emerald Summon Spirit `mv_druid_2_emerald` | 2400 | 2.5 / 24 | +18.1 | Special · prorate over 24s |
| Garnet Summon Spirit `mv_druid_2_garnet` | 920 | 1.5 / 7 | +37.4 | Special · prorate over 12s · erase trigger |
| Opal Summon Spirit `mv_druid_2_opal` | 1020 | 1.5 / 7 | +45.1 | Special · prorate over 18s |
| Ruby Summon Spirit `mv_druid_2_ruby` | 450 | 0.6 / 9 | -11.3 | Special · capacity 3 · Only credit if B delay fits · A/B/C/D = 4/2000/3/0 |
| Sapphire Summon Spirit `mv_druid_2_sapphire` | 840 | 1.5 / 5 | +64.4 | Special · prorate over 4s |
| Nature's Blessing `mv_druid_3` | 0 | 0 / 15 | 241.8 | Defensive · invulnerability trigger · erase trigger |
| Emerald Nature's Blessing `mv_druid_3_emerald` | 0 | 0 / 30 | 0.0 | Defensive · no manual cast · reset protection · SUPER · 8s status · invulnerability trigger · erase trigger · No incoming hits · A/B/C/D = 5/0/0/0 |
| Garnet Nature's Blessing `mv_druid_3_garnet` | 0 | 0 / 5 | +38.7 | Defensive · capacity 2 · base proc 15 % · WARCRY · 8s status · invulnerability trigger · erase trigger · Roll stock on other abilities · A/B/C/D = 2/0/0/0 |
| Opal Nature's Blessing `mv_druid_3_opal` | 0 | 0 / 5 | +6.0 | Defensive · HASTE · 8s status · invulnerability trigger · erase trigger · Gain use after A cooldown actions · A/B/C/D = 4/0/0/0 |
| Ruby Nature's Blessing `mv_druid_3_ruby` | 360 | 0 / 0 | +51.5 | Defensive · wait 8s · invulnerability trigger · erase trigger · A × base P every B while stationary · A/B/C/D = 3/8000/0/0 |
| Sapphire Nature's Blessing `mv_druid_3_sapphire` | 0 | 0 / 15 | +6.6 | Defensive · VANISH · 3s status · invulnerability trigger · erase trigger · Gain use after A hits · A/B/C/D = 20/0/0/0 |

### gunner

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Pistolshot `mv_gunner_0` | 120 | 0.5 / 0 | 255.6 | Primary · capacity 6 · 6 rounds per magazine |
| Emerald Pistolshot `mv_gunner_0_emerald` | 480 | 1.5 / 0 | +67.4 | Primary · capacity 2 · 2 rounds per magazine |
| Garnet Pistolshot `mv_gunner_0_garnet` | 140 | 0.5 / 0 | +31.0 | Primary · capacity 6 · 6 rounds per magazine · B hits solo, up to C targets otherwise · A/B/C/D = 6/2/2/0 |
| Opal Pistolshot `mv_gunner_0_opal` | 360 | 1.2 / 0 | +57.6 | Primary · capacity 3 · 3 rounds per magazine |
| Ruby Pistolshot `mv_gunner_0_ruby` | 170 | 0.6 / 0 | +70.6 | Primary · capacity 8 · 8 rounds per magazine |
| Sapphire Pistolshot `mv_gunner_0_sapphire` | 270 | 1 / 0 | +39.8 | Primary · capacity 4 · 4 rounds per magazine |
| Reload `mv_gunner_1` | 0 | 1.5 / 0 | 255.6 | Secondary · Reload after A shots from P |
| Emerald Reload `mv_gunner_1_emerald` | 0 | 1.5 / 0 | +94.8 | Secondary · Primary +40% · Magazine +C · A/B/C/D = 0.4/0.4/2/0 |
| Garnet Reload `mv_gunner_1_garnet` | 0 | 1.5 / 0 | +94.3 | Secondary · base proc 30 % · Expected bonus per P hit |
| Opal Reload `mv_gunner_1_opal` | 0 | 1.5 / 0 | Random | Secondary · unpredictable effects excluded from numeric comparisons |
| Ruby Reload `mv_gunner_1_ruby` | 0 | 1.5 / 0 | +54.7 | Secondary · P GCD +A and double power · A/B/C/D = 400/0/0/0 |
| Sapphire Reload `mv_gunner_1_sapphire` | 0 | 1.5 / 0 | +46.6 | Secondary · P GCD set to A and power +B · A/B/C/D = 500/30/0/0 |
| Mixed Bomb `mv_gunner_2` | 340 | 1 / 6 | 255.6 | Special |
| Emerald Mixed Bomb `mv_gunner_2_emerald` | 1000 | 1 / 8 | +91.8 | Special · prorate over 6s |
| Garnet Mixed Bomb `mv_gunner_2_garnet` | 480 | 1 / 4 | +60.4 | Special |
| Opal Mixed Bomb `mv_gunner_2_opal` | 340 | 0.8 / 9 | +7.8 | Special · capacity 3 |
| Ruby Mixed Bomb `mv_gunner_2_ruby` | 880 | 1 / 8 | +84.1 | Special |
| Sapphire Mixed Bomb `mv_gunner_2_sapphire` | 510 | 1 / 6 | +34.7 | Special |
| Take Cover `mv_gunner_3` | 0 | 0 / 12 | 255.6 | Defensive · reset GCD · invulnerability trigger · erase trigger |
| Emerald Take Cover `mv_gunner_3_emerald` | 0 | 0 / 12 | +81.7 | Defensive · reset GCD · invulnerability trigger · erase trigger · Bonus on X · A/B/C/D = 5/0/0/0 |
| Garnet Take Cover `mv_gunner_3_garnet` | 0 | 0 / 12 | Random | Defensive · unpredictable effects excluded from numeric comparisons · reset GCD · invulnerability trigger · erase trigger |
| Opal Take Cover `mv_gunner_3_opal` | 0 | 0 / 12 | Random | Defensive · unpredictable effects excluded from numeric comparisons · reset GCD · invulnerability trigger · erase trigger |
| Ruby Take Cover `mv_gunner_3_ruby` | 0 | 0 / 12 | +33.5 | Defensive · reset protection · reset GCD · invulnerability trigger · erase trigger · Special +100% · X CD +B and reset protection · A/B/C/D = 1/5000/0/0 |
| Sapphire Take Cover `mv_gunner_3_sapphire` | 0 | 0 / 12 | +27.8 | Defensive · reset GCD · invulnerability trigger · erase trigger · Special -30% · Double X power before stat penalty · A/B/C/D = 0.3/0/0/0 |

### hammer

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Rabbitsmash `mv_hammer_0` | 180 | 1.2 / 0 | 263.4 | Primary |
| Emerald Rabbitsmash `mv_hammer_0_emerald` | 240 | 2 / 0 | +25.3 | Primary |
| Garnet Rabbitsmash `mv_hammer_0_garnet` | 180 | 1.2 / 0 | +56.5 | Primary · base proc 25 % · Proc tier-2 all buttons |
| Opal Rabbitsmash `mv_hammer_0_opal` | 200 | 1.2 / 0 | +22.5 | Primary · Other CDs −A · A/B/C/D = 1000/0/0/0 |
| Ruby Rabbitsmash `mv_hammer_0_ruby` | 220 | 1.2 / 0 | +176.8 | Primary · Burn after 3s |
| Sapphire Rabbitsmash `mv_hammer_0_sapphire` | 100 | 1.2 / 0 | -12.3 | Primary · no manual cast · Bonus on other abilities or periodic loot |
| Step & Swing `mv_hammer_1` | 100 | 1.2 / 0 | 263.4 | Secondary |
| Emerald Step & Swing `mv_hammer_1_emerald` | 140 | 0 / 4 | +74.7 | Secondary |
| Garnet Step & Swing `mv_hammer_1_garnet` | 130 | 1.2 / 0 | +57.8 | Secondary · tier 1 ×1 to Special |
| Opal Step & Swing `mv_hammer_1_opal` | 90 | 0.6 / 0 | +12.3 | Secondary · blocks chance procs |
| Ruby Step & Swing `mv_hammer_1_ruby` | 0 | 0.8 / 8 | +62.5 | Secondary · BERSERK · 5s status |
| Sapphire Step & Swing `mv_hammer_1_sapphire` | 220 | 1.2 / 0 | +18.0 | Secondary |
| Doublesmash `mv_hammer_2` | 360 | 1.4 / 0 | 263.4 | Special · capacity 5 · 2 × P damage with weapon bonuses · gain stock on other ability |
| Emerald Doublesmash `mv_hammer_2_emerald` | 0 | 1 / 0 | +26.5 | Special · no manual cast · capacity 5 · Primary +30% · Secondary +30% · Special +30% · Defensive +30% · GCDs above A set to B · A/B/C/D = 1000/1000/0.3/0 |
| Garnet Doublesmash `mv_hammer_2_garnet` | 360 | 1.4 / 0 | +47.8 | Special · capacity 5 · base proc 40 % · 2 × P damage with weapon bonuses · gain stock on other ability · Proc restores and charges X · A/B/C/D = 2/0/0/0 |
| Opal Doublesmash `mv_hammer_2_opal` | 360 | 1.4 / 0 | +2.4 | Special · capacity 5 · 2 × P damage with weapon bonuses · gain stock on other ability · Reset cooldowns after B consecutive X · A/B/C/D = 2/4/0/0 |
| Ruby Doublesmash `mv_hammer_2_ruby` | 180 | 1.8 / 0 | +18.4 | Special · capacity 5 · 1 × P damage with weapon bonuses · gain stock on other ability · Multiply by and consume stored uses · A/B/C/D = 1/0/0/0 |
| Sapphire Doublesmash `mv_hammer_2_sapphire` | 300 | 1.4 / 0 | -28.2 | Special · capacity 5 · 3 × S damage with weapon bonuses · gain stock on other ability · Copies S damage per hit · A/B/C/D = 3/0/0/0 |
| Wheel Swing `mv_hammer_3` | 300 | 0 / 15 | 263.4 | Defensive · 3 × S damage with weapon bonuses · add 1.5s to GCD · invulnerability trigger |
| Emerald Wheel Swing `mv_hammer_3_emerald` | 0 | 0 / 8 | +31.7 | Defensive · invulnerability trigger · All abilities +A · A/B/C/D = 0.1/1500/0/0 |
| Garnet Wheel Swing `mv_hammer_3_garnet` | 300 | 0 / 15 | +39.6 | Defensive · reset protection · LUCKY · 5s status · 3 × S damage with weapon bonuses · invulnerability trigger · erase trigger |
| Opal Wheel Swing `mv_hammer_3_opal` | 300 | 0 / 20 | -2.4 | Defensive · capacity 2 · 3 × S damage with weapon bonuses · add 1.5s to GCD · invulnerability trigger |
| Ruby Wheel Swing `mv_hammer_3_ruby` | 720 | 0 / 15 | +34.3 | Defensive · 4 × P damage with weapon bonuses · add 1.5s to GCD · invulnerability trigger · Copies P instead of S · A/B/C/D = 4/1500/0/0 |
| Sapphire Wheel Swing `mv_hammer_3_sapphire` | 500 | 0 / 15 | +16.3 | Defensive · 5 × S damage with weapon bonuses · add 1.5s to GCD · invulnerability trigger |

### hblade

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Full Moon `mv_hblade_0` | 220 | 1.4 / 0 | 233.6 | Primary |
| Emerald Full Moon `mv_hblade_0_emerald` | 320 | 1.4 / 0 | +66.4 | Primary |
| Garnet Full Moon `mv_hblade_0_garnet` | 220 | 1.4 / 0 | +53.9 | Primary · Bonus P every A abilities · A/B/C/D = 4/0/0/0 |
| Opal Full Moon `mv_hblade_0_opal` | 220 | 0.8 / 5 | -21.6 | Primary · capacity 4 |
| Ruby Full Moon `mv_hblade_0_ruby` | 400 | 1.8 / 0 | +68.0 | Primary |
| Sapphire Full Moon `mv_hblade_0_sapphire` | 220 | 1.1 / 0 | +32.7 | Primary |
| Dark Wave `mv_hblade_1` | 60 | 1.4 / 0 | 233.6 | Secondary · tier 1 ×1 to Primary and Special |
| Emerald Dark Wave `mv_hblade_1_emerald` | 180 | 0 / 3 | +85.8 | Secondary · tier 1 ×1 to Special |
| Garnet Dark Wave `mv_hblade_1_garnet` | 220 | 1.4 / 0 | +55.7 | Secondary · capacity 2 · tier 1 ×1 to Primary and Special · erase trigger · Own use generation omitted · A/B/C/D = 2/3/2/0 |
| Opal Dark Wave `mv_hblade_1_opal` | 60 | 1.4 / 0 | +34.7 | Secondary · reset Special near expiry · tier 1 ×1 to Primary and Special |
| Ruby Dark Wave `mv_hblade_1_ruby` | 0 | 1.4 / 6 | +32.3 | Secondary · tier 2 ×1 to Primary and Special |
| Sapphire Dark Wave `mv_hblade_1_sapphire` | 0 | 0.4 / 0 | +44.5 | Secondary · tier 1 ×1 to Primary and Special |
| Spinning Leap `mv_hblade_2` | 300 | 1 / 8 | 233.6 | Special · capacity 2 · invulnerability trigger |
| Emerald Spinning Leap `mv_hblade_2_emerald` | 800 | 1.8 / 8 | +74.3 | Special · invulnerability trigger |
| Garnet Spinning Leap `mv_hblade_2_garnet` | 150 | 1 / 8 | +20.8 | Special · capacity 2 · FLASH-STR · 5s status · invulnerability trigger |
| Opal Spinning Leap `mv_hblade_2_opal` | 200 | 1.2 / 4 | -18.4 | Special · capacity 3 · invulnerability trigger · Consume all uses and multiply by stock · A/B/C/D = 3/1/0/0 |
| Ruby Spinning Leap `mv_hblade_2_ruby` | 600 | 1 / 12 | +19.4 | Special · invulnerability trigger · Stationary reset omitted · A/B/C/D = 3000/0/0/0 |
| Sapphire Spinning Leap `mv_hblade_2_sapphire` | 300 | 1 / 6 | +13.5 | Special · capacity 3 · invulnerability trigger |
| Shadow Barrier `mv_hblade_3` | 0 | 0 / 15 | 233.6 | Defensive · invulnerability trigger · erase trigger |
| Emerald Shadow Barrier `mv_hblade_3_emerald` | 0 | 0 / 15 | +35.0 | Defensive · invulnerability trigger · erase trigger · All abilities +A · A/B/C/D = 0.15/0/0/0 |
| Garnet Shadow Barrier `mv_hblade_3_garnet` | 0 | 0 / 12 | +11.2 | Defensive · base proc 40 % · SUPER · 5s status · invulnerability trigger · erase trigger |
| Opal Shadow Barrier `mv_hblade_3_opal` | 300 | 0 / 8 | +49.0 | Defensive · invulnerability trigger · erase trigger · Copies X base damage · A/B/C/D = 2000/0/0/0 |
| Ruby Shadow Barrier `mv_hblade_3_ruby` | 0 | 0 / 15 | +54.9 | Defensive · tier 2 ×3 to Primary · invulnerability trigger |
| Sapphire Shadow Barrier `mv_hblade_3_sapphire` | 0 | 0 / 15 | 0.0 | Defensive · capacity 2 · invulnerability trigger · erase trigger |

### pyro

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Dimi Fire `mv_pyro_0` | 140 | 0 / 3 | 226.8 | Primary · base proc 50 % · reset Special · tier 1 ×1 to Special |
| Emerald Dimi Fire `mv_pyro_0_emerald` | 120 | 0 / 0 | +30.5 | Primary · automatic · All +20% · Trigger on S · A/B/C/D = 0.2/0/0/0 |
| Garnet Dimi Fire `mv_pyro_0_garnet` | 140 | 0 / 3 | +16.1 | Primary · base proc 50 % · reset Special · tier 1 ×1 to Special · Luck +10% |
| Opal Dimi Fire `mv_pyro_0_opal` | 250 | 0 / 6 | +60.9 | Primary · reset Special · tier 2 ×1 to Special |
| Ruby Dimi Fire `mv_pyro_0_ruby` | 260 | 0 / 3 | +56.4 | Primary · base proc 50 % · reset Special · tier 1 ×1 to Special |
| Sapphire Dimi Fire `mv_pyro_0_sapphire` | 100 | 0 / 3 | +66.2 | Primary · capacity 2 · base proc 50 % · reset Special · tier 1 ×1 to Special |
| Lat Fire `mv_pyro_1` | 100 | 1.2 / 0 | 226.8 | Secondary |
| Emerald Lat Fire `mv_pyro_1_emerald` | 100 | 1.2 / 0 | +85.9 | Secondary · Every B casts ×1.2 and CDs −2s · A/B/C/D = 2/7/0/0 |
| Garnet Lat Fire `mv_pyro_1_garnet` | 0 | 1.2 / 0 | +70.6 | Secondary · base proc 25 % · reset Special · tier 4 ×1 to Special · Also roll P reset and tier-4 charge, CDs +A · A/B/C/D = 3000/0/0/0 |
| Opal Lat Fire `mv_pyro_1_opal` | 100 | 1.2 / 0 | +64.9 | Secondary · Other CDs −B · A/B/C/D = 2/1000/0/0 |
| Ruby Lat Fire `mv_pyro_1_ruby` | 0 | 1.6 / 0 | +47.7 | Secondary · reset Primary · tier 2 ×1 to Primary |
| Sapphire Lat Fire `mv_pyro_1_sapphire` | 100 | 1.2 / 0 | +47.3 | Secondary · base proc 40 % · Roll B extra hits · A/B/C/D = 2/3/0/0 |
| Flare Kick `mv_pyro_2` | 260 | 1.4 / 12 | 226.8 | Special |
| Emerald Flare Kick `mv_pyro_2_emerald` | 500 | 0 / 6 | +82.7 | Special · reset protection |
| Garnet Flare Kick `mv_pyro_2_garnet` | 250 | 1.4 / 12 | +29.9 | Special · base proc 50 % · Charged hit rolls double |
| Opal Flare Kick `mv_pyro_2_opal` | 260 | 1.4 / 12 | +11.3 | Special · capacity 2 |
| Ruby Flare Kick `mv_pyro_2_ruby` | 350 | 1.4 / 20 | +27.6 | Special |
| Sapphire Flare Kick `mv_pyro_2_sapphire` | 360 | 1.4 / 5 | +62.4 | Special · erase trigger |
| Smokestep `mv_pyro_3` | 0 | 0 / 15 | 226.8 | Defensive · reset Primary · tier 1 ×1 to Primary · invulnerability trigger · erase trigger |
| Emerald Smokestep `mv_pyro_3_emerald` | 0 | 0 / 15 | +26.8 | Defensive · capacity 2 · reset Primary · tier 1 ×1 to Primary · invulnerability trigger · erase trigger |
| Garnet Smokestep `mv_pyro_3_garnet` | 0 | 0 / 15 | +47.2 | Defensive · base proc 10 % · reset Primary · tier 1 ×1 to Primary · invulnerability trigger · erase trigger · Attacks roll D reset |
| Opal Smokestep `mv_pyro_3_opal` | 0 | 0 / 12 | +43.7 | Defensive · reset Primary · tier 2 ×1 to Primary and Special · invulnerability trigger · erase trigger · Also reset and tier-2 charge X |
| Ruby Smokestep `mv_pyro_3_ruby` | 450 | 0 / 15 | +36.8 | Defensive · reset Primary · tier 1 ×1 to Primary · invulnerability trigger · erase trigger |
| Sapphire Smokestep `mv_pyro_3_sapphire` | 0 | 0 / 12 | +23.9 | Defensive · reset Primary · tier 1 ×1 to Primary · GHOST · 3s status · invulnerability trigger · erase trigger · P preserves stealth |

### shadow

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Anger `mv_shadow_0` | 200 | 1 / 0 | 267.2 | Primary · lock one random attack |
| Emerald Anger `mv_shadow_0_emerald` | 200 | 1 / 0 | +101.5 | Primary · lock one random attack · Every B casts hit C times and use D-field GCD · A/B/C/D = 2/4/10/2000 |
| Garnet Anger `mv_shadow_0_garnet` | 200 | 1 / 0 | +57.7 | Primary · base proc 25 % · lock one random attack · Expected bonus per ability hit · A/B/C/D = 2/0/0/0 |
| Opal Anger `mv_shadow_0_opal` | 200 | 1 / 0 | +11.6 | Primary · lock one random attack · Reset CDs below B remaining · A/B/C/D = 2/4000/0/0 |
| Ruby Anger `mv_shadow_0_ruby` | 200 | 1 / 0 | +159.0 | Primary · lock one random attack · Tier-4 P on invulnerability · A/B/C/D = 2/0/0/0 |
| Sapphire Anger `mv_shadow_0_sapphire` | 200 | 1 / 0 | +140.5 | Primary · lock one random attack · Extra hit on S · A/B/C/D = 2/0/0/0 |
| Envy `mv_shadow_1` | 180 | 1 / 0 | 267.2 | Secondary · lock one random attack · invulnerability trigger |
| Emerald Envy `mv_shadow_1_emerald` | 180 | 1 / 0 | +42.0 | Secondary · lock one random attack · invulnerability trigger · +B per repeat up to C · A/B/C/D = 2/0.3/9/0 |
| Garnet Envy `mv_shadow_1_garnet` | 0 | 1 / 0 | +30.1 | Secondary · base proc 40 % · lock one random attack · Independent X and D resets with tier-2 charge · A/B/C/D = 2/3/0/0 |
| Opal Envy `mv_shadow_1_opal` | 180 | 1 / 0 | +40.0 | Secondary · SHADOWCURSE · 5s status · lock one random attack · invulnerability trigger |
| Ruby Envy `mv_shadow_1_ruby` | 180 | 1 / 0 | +125.0 | Secondary · lock one random attack · invulnerability trigger · Double assuming leap · A/B/C/D = 2/3/0/0 |
| Sapphire Envy `mv_shadow_1_sapphire` | 220 | 1 / 0 | +57.7 | Secondary · lock one random attack · invulnerability trigger · Other buttons charge S · A/B/C/D = 2/3/0/0 |
| Sadness `mv_shadow_2` | 250 | 1 / 4 | 267.2 | Special · lock one random attack |
| Emerald Sadness `mv_shadow_2_emerald` | 250 | 1 / 4 | Random | Special · unpredictable effects excluded from numeric comparisons · lock one random attack |
| Garnet Sadness `mv_shadow_2_garnet` | 280 | 1 / 4 | +43.7 | Special · Shadowcry · 5s status · lock one random attack · erase trigger |
| Opal Sadness `mv_shadow_2_opal` | 1000 | 1 / 15 | +32.9 | Special · wait 15s · blocks chance procs · lock one random attack |
| Ruby Sadness `mv_shadow_2_ruby` | 250 | 1 / 4 | +50.0 | Special · base proc 40 % · reset Special · tier 2 ×1 to Special · lock one random attack |
| Sapphire Sadness `mv_shadow_2_sapphire` | 250 | 0 / 4 | +58.9 | Special · lock one random attack |
| Panic `mv_shadow_3` | 360 | 1 / 15 | 267.2 | Defensive · lock one random attack · invulnerability trigger · erase trigger |
| Emerald Panic `mv_shadow_3_emerald` | 900 | 1 / 20 | +29.0 | Defensive · reset protection · lock one random attack · invulnerability trigger · erase trigger |
| Garnet Panic `mv_shadow_3_garnet` | 560 | 1 / 15 | +24.7 | Defensive · lock one random attack · invulnerability trigger · erase trigger · Luck +10% |
| Opal Panic `mv_shadow_3_opal` | 270 | 1 / 10 | +50.8 | Defensive · HASTE · 10s status · lock one random attack · invulnerability trigger · erase trigger |
| Ruby Panic `mv_shadow_3_ruby` | 300 | 1 / 15 | +238.0 | Defensive · lock one random attack · invulnerability trigger · erase trigger · Bonus explosion on invulnerability · A/B/C/D = 4/0/0/0 |
| Sapphire Panic `mv_shadow_3_sapphire` | 360 | 0 / 10 | +30.7 | Defensive · lock one random attack · invulnerability trigger · erase trigger |

### sniper

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Arrowshot `mv_sniper_0` | 200 | 1.5 / 0 | 258.5 | Primary |
| Emerald Arrowshot `mv_sniper_0_emerald` | 700 | 2 / 8 | +96.0 | Primary · wait 8s |
| Garnet Arrowshot `mv_sniper_0_garnet` | 200 | 1.5 / 0 | 0.0 | Primary · Random buff omitted |
| Opal Arrowshot `mv_sniper_0_opal` | 270 | 1.5 / 4 | +42.5 | Primary · refill Special |
| Ruby Arrowshot `mv_sniper_0_ruby` | 200 | 1.5 / 0 | +113.1 | Primary · Burn after 3s |
| Sapphire Arrowshot `mv_sniper_0_sapphire` | 200 | 1.3 / 0 | +26.5 | Primary |
| Rabbitsnare `mv_sniper_1` | 100 | 1.2 / 5 | 258.5 | Secondary · Snare 200 and X reset at expiry · 5s status |
| Emerald Rabbitsnare `mv_sniper_1_emerald` | 100 | 1.2 / 8 | +49.8 | Secondary · Snare 250 and X reset at expiry · 8s status · Fully restore and charge X on expiry |
| Garnet Rabbitsnare `mv_sniper_1_garnet` | 0 | 0.6 / 5 | +45.2 | Secondary · base proc 50 % · self reset · refill Special · tier 2 ×1 to Special |
| Opal Rabbitsnare `mv_sniper_1_opal` | 100 | 1.2 / 5 | +44.9 | Secondary · Snare 200 and X reset at expiry · 5s status · Debuff factor +A · A/B/C/D = 1/0/0/0 |
| Ruby Rabbitsnare `mv_sniper_1_ruby` | 350 | 1.2 / 0 | +45.9 | Secondary · Only after different button |
| Sapphire Rabbitsnare `mv_sniper_1_sapphire` | 100 | 1.2 / 5 | +60.2 | Secondary · Snare 250 and X reset at expiry · 5s status · A bonus hits on debuffs · A/B/C/D = 2/0/0/0 |
| Barrage `mv_sniper_2` | 270 | 1.2 / 10 | 258.5 | Special · capacity 3 |
| Emerald Barrage `mv_sniper_2_emerald` | 330 | 1.8 / 10 | +10.0 | Special · capacity 3 · Multiply by and consume stock · A/B/C/D = 3/3/0/0 |
| Garnet Barrage `mv_sniper_2_garnet` | 330 | 1.2 / 10 | +34.3 | Special · capacity 3 · base proc 10 % · tier 4 ×1 to Primary |
| Opal Barrage `mv_sniper_2_opal` | 330 | 1.2 / 10 | +20.8 | Special · capacity 3 · Other CDs −C · A/B/C/D = 3/3/1000/0 |
| Ruby Barrage `mv_sniper_2_ruby` | 560 | 1.8 / 20 | +48.6 | Special · capacity 3 |
| Sapphire Barrage `mv_sniper_2_sapphire` | 220 | 0.8 / 8 | +6.5 | Special · capacity 5 |
| Careful Aim `mv_sniper_3` | 0 | 0 / 10 | 258.5 | Defensive · tier 2 ×1 to Primary · invulnerability trigger |
| Emerald Careful Aim `mv_sniper_3_emerald` | 0 | 0 / 20 | +48.1 | Defensive · tier 2 ×1 to Primary · STILLNESS · invulnerability trigger |
| Garnet Careful Aim `mv_sniper_3_garnet` | 0 | 0 / 10 | +12.3 | Defensive · tier 2 ×1 to Primary · invulnerability trigger · Also tier-2 S |
| Opal Careful Aim `mv_sniper_3_opal` | 0 | 0 / 10 | +9.9 | Defensive · capacity 2 · invulnerability trigger · All +20% |
| Ruby Careful Aim `mv_sniper_3_ruby` | 0 | 0 / 15 | +8.2 | Defensive · tier 4 ×1 to Primary · invulnerability trigger |
| Sapphire Careful Aim `mv_sniper_3_sapphire` | 0 | 0 / 10 | +9.8 | Defensive · tier 2 ×1 to Primary · VANISH · 3s status · invulnerability trigger |

### spsword

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Sword Thrust `mv_spsword_0` | 90 | 1 / 0 | 211.6 | Primary · double with Darkspell |
| Emerald Sword Thrust `mv_spsword_0_emerald` | 140 | 1 / 0 | +145.4 | Primary · double with Darkspell · Preserve Darkspell |
| Garnet Sword Thrust `mv_spsword_0_garnet` | 110 | 1 / 0 | +52.6 | Primary · tier 1 ×1 to Special · double with Darkspell |
| Opal Sword Thrust `mv_spsword_0_opal` | 330 | 1 / 0 | +79.8 | Primary · Up to A hits consuming B Darkspell · A/B/C/D = 3/2/0/0 |
| Ruby Sword Thrust `mv_spsword_0_ruby` | 360 | 1.4 / 0 | +95.0 | Primary · tier 2 ×1 to Secondary · Up to A hits, spend B, charge S if ≤C left · A/B/C/D = 4/3/3/0 |
| Sapphire Sword Thrust `mv_spsword_0_sapphire` | 90 | 0.6 / 0 | +67.7 | Primary · double with Darkspell |
| Siphon Spell `mv_spsword_1` | 80 | 1.5 / 0 | 211.6 | Secondary · gain 5 Darkspell per target up to 9 · double with Darkspell |
| Emerald Siphon Spell `mv_spsword_1_emerald` | 80 | 0 / 4 | +67.0 | Secondary · automatic · gain 9 Darkspell per target up to 9 |
| Garnet Siphon Spell `mv_spsword_1_garnet` | 120 | 1.5 / 0 | +58.9 | Secondary · base proc 50 % · reset Defensive · gain 7 Darkspell per target up to 9 · double with Darkspell · Reset threshold omitted · A/B/C/D = 7/9/3/0 |
| Opal Siphon Spell `mv_spsword_1_opal` | 80 | 1.5 / 0 | +22.7 | Secondary · gain 5 Darkspell per target up to 9 · double with Darkspell · Bonus on modeled debuff · A/B/C/D = 5/9/0/0 |
| Ruby Siphon Spell `mv_spsword_1_ruby` | 160 | 1.8 / 0 | +80.4 | Secondary · gain 9 Darkspell per target up to 9 · Multiply by C at or below D, no consumption · A/B/C/D = 9/9/4/3 |
| Sapphire Siphon Spell `mv_spsword_1_sapphire` | 60 | 1.1 / 0 | +57.2 | Secondary · gain 7 Darkspell per target up to 9 · double with Darkspell · C extra hits below D threshold · A/B/C/D = 7/9/4/3 |
| Magicked Fleche `mv_spsword_2` | 120 | 0.8 / 10 | 211.6 | Special · capacity 3 · double with Darkspell |
| Emerald Magicked Fleche `mv_spsword_2_emerald` | 340 | 1 / 0 | +98.9 | Special · double with Darkspell · Requires exactly A Darkspell · A/B/C/D = 5/0/0/0 |
| Garnet Magicked Fleche `mv_spsword_2_garnet` | 140 | 0.8 / 10 | +21.8 | Special · capacity 3 · base proc 30 % · double with Darkspell · Proc restores and charges X · A/B/C/D = 3/0/0/0 |
| Opal Magicked Fleche `mv_spsword_2_opal` | 420 | 0.8 / 10 | +15.1 | Special · capacity 3 · Up to B hits consuming C Darkspell · A/B/C/D = 3/3/2/0 |
| Ruby Magicked Fleche `mv_spsword_2_ruby` | 140 | 1.5 / 10 | +46.2 | Special · Multiply by all Darkspell and consume it · A/B/C/D = 3/0/0/0 |
| Sapphire Magicked Fleche `mv_spsword_2_sapphire` | 160 | 0.8 / 10 | +20.7 | Special · capacity 5 · double with Darkspell |
| Novi Dark `mv_spsword_3` | 50 | 0 / 15 | 211.6 | Defensive · HEX · 5s status · double with Darkspell · invulnerability trigger · erase trigger |
| Emerald Novi Dark `mv_spsword_3_emerald` | 50 | 0 / 15 | +20.8 | Defensive · HEX · 40/s · 7s status · double with Darkspell · invulnerability trigger · erase trigger |
| Garnet Novi Dark `mv_spsword_3_garnet` | 150 | 0 / 15 | +26.7 | Defensive · ANTIHEX · 8s status · double with Darkspell · invulnerability trigger · erase trigger · ×1.2, random buff omitted |
| Opal Novi Dark `mv_spsword_3_opal` | 50 | 0 / 15 | +11.0 | Defensive · SHADOWCURSE · 7s status · double with Darkspell · invulnerability trigger · erase trigger |
| Ruby Novi Dark `mv_spsword_3_ruby` | 300 | 0 / 15 | +39.7 | Defensive · HEX · 5s status · double with Darkspell · invulnerability trigger · erase trigger |
| Sapphire Novi Dark `mv_spsword_3_sapphire` | 50 | 0 / 10 | +7.6 | Defensive · HEX · 5s status · double with Darkspell · invulnerability trigger · erase trigger |

### wizard

| Skill | Power | GCD / CD | DPS | Calculation and conditions |
|---|---:|---:|---:|---|
| Dimi Moonburst `mv_wizard_0` | 210 | 1.5 / 0 | 244.8 | Primary |
| Emerald Dimi Moonburst `mv_wizard_0_emerald` | 240 | 1.5 / 0 | +17.4 | Primary |
| Garnet Dimi Moonburst `mv_wizard_0_garnet` | 210 | 1.5 / 0 | +72.9 | Primary · D grants Flow-P |
| Opal Dimi Moonburst `mv_wizard_0_opal` | 250 | 1.5 / 0 | +29.7 | Primary · Other CDs −A · A/B/C/D = 2000/0/0/0 |
| Ruby Dimi Moonburst `mv_wizard_0_ruby` | 550 | 1.5 / 8 | +28.7 | Primary · refill Defensive |
| Sapphire Dimi Moonburst `mv_wizard_0_sapphire` | 100 | 0.5 / 0 | +60.0 | Primary |
| Lat Moonburst `mv_wizard_1` | 120 | 1.2 / 0 | 244.8 | Secondary · tier 1 ×1 to Special |
| Emerald Lat Moonburst `mv_wizard_1_emerald` | 120 | 1.2 / 0 | +59.6 | Secondary · tier 1 ×3 to Primary and Special |
| Garnet Lat Moonburst `mv_wizard_1_garnet` | 0 | 1.2 / 3 | +33.6 | Secondary · base proc 50 % · reset Special · tier 4 ×1 to Special |
| Opal Lat Moonburst `mv_wizard_1_opal` | 0 | 1.2 / 0 | +3.8 | Secondary · tier 2 ×1 to Special |
| Ruby Lat Moonburst `mv_wizard_1_ruby` | 220 | 1.2 / 0 | +55.8 | Secondary · tier 1 ×1 to Special |
| Sapphire Lat Moonburst `mv_wizard_1_sapphire` | 50 | 1.2 / 0 | +43.7 | Secondary · no manual cast · Extra strike per other button |
| Astral Swirl `mv_wizard_2` | 280 | 1.2 / 7 | 244.8 | Special · base proc 30 % · reset via P |
| Emerald Astral Swirl `mv_wizard_2_emerald` | 700 | 1.2 / 12 | +53.2 | Special |
| Garnet Astral Swirl `mv_wizard_2_garnet` | 380 | 1.2 / 7 | +53.1 | Special · base proc 50 % · reset via P |
| Opal Astral Swirl `mv_wizard_2_opal` | 320 | 1.2 / 5 | +26.2 | Special · CDs −A · A/B/C/D = 2000/0/0/0 |
| Ruby Astral Swirl `mv_wizard_2_ruby` | 400 | 1.2 / 7 | +54.4 | Special · reset via D |
| Sapphire Astral Swirl `mv_wizard_2_sapphire` | 360 | 1.2 / 7 | +27.1 | Special · base proc 30 % · reset via P · erase trigger |
| Astral Seal `mv_wizard_3` | 0 | 0 / 20 | 244.8 | Defensive · capacity 2 · ASTRA · 10s field · invulnerability trigger · erase trigger |
| Emerald Astral Seal `mv_wizard_3_emerald` | 0 | 0 / 20 | +10.6 | Defensive · capacity 3 · invulnerability trigger · erase trigger · All abilities +A · A/B/C/D = 0.2/3/0/0 |
| Garnet Astral Seal `mv_wizard_3_garnet` | 0 | 0 / 20 | +2.0 | Defensive · capacity 2 · reset protection · LUCKY · 5s field · invulnerability trigger · erase trigger |
| Opal Astral Seal `mv_wizard_3_opal` | 0 | 0 / 20 | +41.1 | Defensive · capacity 2 · REPEAT · 10s field · invulnerability trigger · erase trigger |
| Ruby Astral Seal `mv_wizard_3_ruby` | 0 | 0 / 20 | +53.8 | Defensive · capacity 2 · NOVA · 8s field · invulnerability trigger · erase trigger |
| Sapphire Astral Seal `mv_wizard_3_sapphire` | 0 | 0 / 20 | +8.1 | Defensive · capacity 2 · GHOST · 3s field · invulnerability trigger · erase trigger |
