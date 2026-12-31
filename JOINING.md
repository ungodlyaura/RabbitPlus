# Late join research for Steam build 26545468

The installed Windows runner uses compiled GameMaker scripts. This is a development note for the next implementation pass. Rabbit+ 0.6.14 changes admission during online adventures.

## Observations from the local executable

* The normal starting area sets Steam joinability in `obj_notchExStart` Create and CleanUp. The host also references `firstBattle` in `scr_lobbyhost_handle_buffer`. Preserve Steam identity, lobby access, password, version and capacity checks.
* `scrc_lb_join` invokes `scr_lobbyhost_send_all_info` for lobby membership. `scr_lobbyhost_buff_adventuredata` carries seed, stage and difficulty. `scr_lobbyhost_buff_hallwaydata` carries the notches. Neither provides a full live party snapshot.
* `scrc_h_status_loot`, `scrc_h_status_playerinfo`, `scrc_h_status_potion` and `scrc_h_status_upgrade` at 0x141b5d050, 0x141b5d170, 0x141b5d290 and 0x141b5d3b0 are empty in this runner. A joining client needs custom state transfer and native player creation.
* `scr_charselect2_spawn_ally` consumes a character choice instance. `scr_charselect2_start_run` sets input and client ownership. `scr_allyremove_swap` can change native player indices. Use Steam identity and local ordinal to associate held items.
* `scr_notchexbattle_update_free` spawns the exit. `scr_hallwayprogress_move_next` advances the map and invokes save functions. Never replay old battles or advance through previous notches to reconstruct progress.

## Code status

LateJoin uses the existing Steam extension and the native host packet verifier. SendJoinInfo adds targeted native status, spawn, adventure and hallway commands. JoinTransfers publishes host state via Steam channel 183 and aligns the late client’s hallway cursor independently of roster arrival. JoinBootstrap rebuilds missing native spawn records for the arriving client only and retries character status. The first late phase is pinned until the hallway is loaded so a later phase cannot double-advance the guest. Reconnect checks the original character on both peers. CatchupMenu opens the native loot row for every peer. The host accepts one ticketed pick from the eligible guest. Continue Run snapshots the host history to Continue.json on scene changes.

The guest relies on the native spectator, chooser, spawner, hallway and proceed objects. No mid-battle enemy or projectile snapshot is available. A complete Steam test must check admission, actual spectator view, synchronized progression into the next battle, reconnect lock, matching items and equipment effects. Test an existing spectator and a fresh mid-run Steam invitation separately. Do not infer multiplayer success from the offline tests.

Run `dotnet build tests -c Release` and then `/usr/bin/dotnet tests/bin/Release/net8.0/RunTests.dll` on this laptop.
