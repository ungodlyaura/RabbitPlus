from pathlib import Path
import asyncio
import json
import struct
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "linux"))
import discord_bridge as bridge


class Connection:
    def __init__(self):
        self.frames = []

    def write(self, data):
        op, size = struct.unpack("<II", data[:8])
        assert size == len(data) - 8
        self.frames.append((op, json.loads(data[8:])))

    async def drain(self):
        pass


class DiscordTest(unittest.IsolatedAsyncioTestCase):
    async def test_join(self):
        secret = "rp1:109775240000000123:76561198000000123"
        reader = asyncio.StreamReader()
        writer = Connection()
        for event, value in [("READY", ""), ("ACTIVITY_JOIN", secret + " --exec"),
                             ("ACTIVITY_JOIN", secret)]:
            body = json.dumps(dict(cmd="DISPATCH", evt=event, data=dict(secret=value))).encode()
            reader.feed_data(struct.pack("<II", 1, len(body)) + body)
        reader.feed_data(struct.pack("<II", 2, 0))
        with patch.object(bridge, "current", return_value={"details": "Dancer"}), \
             patch.object(bridge.subprocess, "Popen") as launch:
            await bridge.session(reader, writer)
            launch.assert_called_once_with(["xdg-open", "steam://joinlobby/2132850/109775240000000123/76561198000000123"], start_new_session=True)
        self.assertEqual(writer.frames[0], (0, dict(v=1, client_id=bridge.APP)))
        self.assertEqual(writer.frames[1][1]["evt"], "ACTIVITY_JOIN")
        self.assertEqual(writer.frames[2][1]["cmd"], "SET_ACTIVITY")


if __name__ == "__main__":
    unittest.main()
