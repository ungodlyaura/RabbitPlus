#!/usr/bin/env python3
"""Relay Rabbit+'s own Proton status to the local Discord desktop socket."""
import asyncio
import fcntl
import sys
import json
import os
from pathlib import Path
import struct
import subprocess
import time
import uuid

APP = "1588248306478485517"
DEFAULT_STATUS = Path(os.getenv("RABBITPLUS_STATUS", str(Path.home() /
    ".local/share/Steam/steamapps/compatdata/2132850/pfx/drive_c/users/steamuser/AppData/Roaming/RabbitPlus/discord.json")))


STATUS = Path(sys.argv[1]) if __name__ == "__main__" and len(sys.argv)==2 else DEFAULT_STATUS

def current():
    try:
        if time.time() - STATUS.stat().st_mtime < 13:
            return json.loads(STATUS.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        pass
    return None


def join_uri(secret):
    if not isinstance(secret, str):
        return None
    parts = secret.split(":")
    if len(parts) != 3 or parts[0] != "rp1" or not all(
            x.isascii() and x.isdecimal() and len(x) <= 20 for x in parts[1:]):
        return None
    lobby, owner = map(int, parts[1:])
    if lobby >> 52 == 0x018 and owner >> 52 == 0x011 and secret == f"rp1:{lobby}:{owner}":
        return f"steam://joinlobby/2132850/{lobby}/{owner}"


async def send(writer, opcode, body):
    if not isinstance(body, bytes):
        body = json.dumps(body).encode()
    writer.write(struct.pack("<II", opcode, len(body)) + body)
    await writer.drain()


async def session(reader, writer):
    await send(writer, 0, dict(v=1, client_id=APP))
    previous = None
    ready = False
    next_update = 0
    start = time.monotonic()
    while (status := current()) is not None:
        if not ready and time.monotonic() > start + 12:
            return
        if ready and previous != status and time.monotonic() >= next_update:
            await send(writer, 1, dict(cmd="SET_ACTIVITY", nonce=str(uuid.uuid4()),
                                       args=dict(pid=os.getpid(), activity=status)))
            previous, next_update = status, time.monotonic() + 5
        try:
            header = await asyncio.wait_for(reader.readexactly(8), 1)
        except asyncio.TimeoutError:
            continue
        op, length = struct.unpack("<II", header)
        if op == 2 or length > 65536:
            return
        body = await asyncio.wait_for(reader.readexactly(length), 5)
        if op == 3:
            await send(writer, 4, body)
        if op != 1:
            continue
        message = json.loads(body)
        event = message.get("evt")
        if event == "READY":
            ready = True
            await send(writer, 1, dict(cmd="SUBSCRIBE", evt="ACTIVITY_JOIN", nonce=str(uuid.uuid4())))
        elif event == "ACTIVITY_JOIN" and ready and message.get("cmd") == "DISPATCH":
            uri = join_uri(message["data"].get("secret"))
            if uri:
                subprocess.Popen(["xdg-open", uri], start_new_session=True)
        elif event == "ERROR":
            print("Discord rejected", message.get("cmd"), message.get("data", {}).get("code"), flush=True)


async def main():
    runtime = Path(os.environ.get("XDG_RUNTIME_DIR", f"/run/user/{os.getuid()}"))
    while current() is not None:
        for directory in (runtime, runtime / "app/com.discordapp.Discord",
                          runtime / "app/dev.vencord.Vesktop"):
            for sock in sorted(directory.glob("discord-ipc-[0-9]")):
                if not sock.is_socket() or sock.stat().st_uid != os.getuid():
                    continue
                try:
                    reader, writer = await asyncio.open_unix_connection(sock)
                    try:
                        await session(reader, writer)
                    finally:
                        writer.close()
                except (OSError, asyncio.IncompleteReadError, asyncio.TimeoutError, ValueError):
                    continue
                break
            else:
                continue
            break
        await asyncio.sleep(5)


async def heartbeat():
    while current() is not None:
        Path(str(STATUS) + ".bridge").touch()
        await asyncio.sleep(5)


async def run():
    task = asyncio.create_task(heartbeat())
    try:
        await main()
    finally:
        task.cancel()


if __name__ == "__main__":
    # Older versions may already have a systemd watcher for this prefix.
    watcher = Path.home() / ".config/systemd/user/default.target.wants/rabbitplus-discord.path"
    if len(sys.argv) == 2 and watcher.exists() and STATUS.resolve() == DEFAULT_STATUS.resolve():
        Path(str(STATUS) + ".bridge").touch()
        sys.exit(0)
    with Path(str(STATUS) + ".lock").open("a") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            sys.exit(0)
        asyncio.run(run())
