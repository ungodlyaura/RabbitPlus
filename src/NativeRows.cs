using System.Runtime.InteropServices;
using System.Security.Cryptography;
namespace RabbitSteel.ShopReroll;

public unsafe partial class Mod {
    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern bool VirtualProtect(nint address,nuint length,uint protection,out uint previous);
    [DllImport("kernel32.dll")]
    private static extern bool FlushInstructionCache(nint process,nint address,nuint length);
    private int installedWidth;
    // GameMaker compiles inventory row bases into each caller. Keep edits in
    // memory and require both the exact supported build and original operands.
    private bool SetRowConstants(int width) {
        if(installedWidth!=0) return installedWidth==width;
        var module=System.Diagnostics.Process.GetCurrentProcess().MainModule!;
        using var file=File.OpenRead(module.FileName);
        if(Convert.ToHexString(SHA256.HashData(file))!="D4B437F243F8D3C2ED3A5ADCA3CF347942091F6916F4B0C85560E0BF9E308180") {
            JoinLog("unrecognized game build, retaining native inventory layout"); return false;
        }
        (int Offset,int Old,int New)[] values=[
            // Clearing potions must never touch the new weapon rows.
            (0x147dd3d,15,3+3*width),
            // Item drawer, highlight, focus, info and selectable row limits.
            (0x2452b5f,19,3+4*width),
            (0x14ac02d,19,3+4*width),
            (0x14ad7ee,19,3+4*width),
            (0x14aef8d,19,3+4*width),
            (0x14afff9,19,3+4*width),
            (0x14b3e5a,19,3+4*width),
            (0x14b7b1f,19,3+4*width),
            (0x14b806b,19,3+4*width),
            // scr_itemsys_draw_item row IDs in compiled switch tables
            (0x14745ba,11,3+2*width),(0x14745d0,12,4+2*width),(0x14745e6,13,5+2*width),(0x14745fc,14,6+2*width),
            (0x1474612,15,3+3*width),(0x1474628,16,4+3*width),(0x147463e,17,5+3*width),(0x1474654,18,6+3*width),
            // scr_itemsys_getposvx row IDs in compiled switch tables
            (0x147e5cb,11,3+2*width),(0x147e5e1,7,3+1*width),(0x147e5f7,15,3+3*width),(0x147e60c,12,4+2*width),
            (0x147e627,8,4+1*width),(0x147e642,16,4+3*width),(0x147e65d,13,5+2*width),(0x147e67c,9,5+1*width),
            (0x147e69b,17,5+3*width),(0x147e6ba,14,6+2*width),(0x147e6d9,10,6+1*width),(0x147e6f8,18,6+3*width),
            // scr_itemsys_getposvy row IDs in compiled switch tables
            (0x147fe3d,11,3+2*width),(0x147fe53,12,4+2*width),(0x147fe69,13,5+2*width),(0x147fe7f,14,6+2*width),
            (0x147fe94,15,3+3*width),(0x147feaf,16,4+3*width),(0x147feca,17,5+3*width),(0x147fee5,18,6+3*width),
            (0x147ff00,7,3+1*width),(0x147ff1b,8,4+1*width),(0x147ff36,9,5+1*width),(0x147ff51,10,6+1*width),
            (0x1480252,11,3+2*width),(0x1480268,12,4+2*width),(0x148027e,13,5+2*width),(0x1480294,14,6+2*width),
            (0x14802aa,15,3+3*width),(0x14802c0,16,4+3*width),(0x14802d6,17,5+3*width),(0x14802ec,18,6+3*width),
            (0x147f2a2,11,3+2*width),(0x147f2b8,7,3+1*width),(0x147f2ce,15,3+3*width),(0x147f2e3,12,4+2*width),
            (0x147f2fe,8,4+1*width),(0x147f319,16,4+3*width),(0x147f334,13,5+2*width),(0x147f353,9,5+1*width),
            (0x147f372,17,5+3*width),(0x147f391,14,6+2*width),(0x147f3b0,10,6+1*width),(0x147f3cf,18,6+3*width),
            (0x147fb92,11,3+2*width),(0x147fba8,12,4+2*width),(0x147fbbe,13,5+2*width),(0x147fbd4,14,6+2*width),
            (0x147fbea,15,3+3*width),(0x147fc00,16,4+3*width),(0x147fc16,17,5+3*width),(0x147fc2c,18,6+3*width),
            (0x147fc42,7,3+1*width),(0x147fc58,8,4+1*width),(0x147fc6e,9,5+1*width),(0x147fc84,10,6+1*width),
            // scr_itemsys_getposx row IDs in compiled switch tables
            (0x14808dc,11,3+2*width),(0x14808f2,7,3+1*width),(0x1480908,15,3+3*width),(0x148091d,12,4+2*width),
            (0x1480938,8,4+1*width),(0x1480953,16,4+3*width),(0x148096e,13,5+2*width),(0x148098d,9,5+1*width),
            (0x14809ac,17,5+3*width),(0x14809cb,14,6+2*width),(0x14809ea,10,6+1*width),(0x1480a09,18,6+3*width),
            // scr_itemsys_getposy row IDs in compiled switch tables
            (0x14819ab,11,3+2*width),(0x14819c1,12,4+2*width),(0x14819d7,13,5+2*width),(0x14819ed,14,6+2*width),
            (0x1481a03,15,3+3*width),(0x1481a19,16,4+3*width),(0x1481a2f,17,5+3*width),(0x1481a45,18,6+3*width),
            (0x1481a5b,7,3+1*width),(0x1481a71,8,4+1*width),(0x1481a87,9,5+1*width),(0x1481a9d,10,6+1*width),
            (0x1481c44,11,3+2*width),(0x1481c5a,12,4+2*width),(0x1481c70,13,5+2*width),(0x1481c86,14,6+2*width),
            (0x1481c9b,15,3+3*width),(0x1481cb6,16,4+3*width),(0x1481cd1,17,5+3*width),(0x1481cec,18,6+3*width),
            (0x1481d07,7,3+1*width),(0x1481d22,8,4+1*width),(0x1481d3d,9,5+1*width),(0x1481d58,10,6+1*width),
            (0x1482036,11,3+2*width),(0x148204c,12,4+2*width),(0x1482062,13,5+2*width),(0x1482078,14,6+2*width),
            (0x148208e,15,3+3*width),(0x14820a4,16,4+3*width),(0x14820ba,17,5+3*width),(0x14820d0,18,6+3*width),
            (0x148149a,11,3+2*width),(0x14814b0,7,3+1*width),(0x14814c6,15,3+3*width),(0x14814db,12,4+2*width),
            (0x14814f6,8,4+1*width),(0x1481511,16,4+3*width),(0x148152c,13,5+2*width),(0x148154b,9,5+1*width),
            (0x148156a,17,5+3*width),(0x1481589,14,6+2*width),(0x14815a8,10,6+1*width),(0x14815c7,18,6+3*width),
            // scr_itemsys_is_player_row row IDs in compiled switch tables
            (0x1488065,7,3+1*width),(0x148807b,8,4+1*width),(0x1488091,9,5+1*width),(0x14880a7,10,6+1*width),
            (0x14880bd,11,3+2*width),(0x14880d3,12,4+2*width),(0x14880e9,13,5+2*width),(0x14880ff,14,6+2*width),
            (0x1488115,15,3+3*width),(0x148812b,16,4+3*width),(0x1488141,17,5+3*width),(0x1488157,18,6+3*width),
            // scr_itemsys_update_info_spectator row IDs in compiled switch tables
            (0x14b1d0e,7,3+1*width),(0x14b1d24,11,3+2*width),(0x14b1d3a,15,3+3*width),(0x14b1d6b,8,4+1*width),
            (0x14b1d87,12,4+2*width),(0x14b1da3,16,4+3*width),(0x14b1dde,9,5+1*width),(0x14b1dfd,13,5+2*width),
            (0x14b1e1c,17,5+3*width),(0x14b1e5a,10,6+1*width),(0x14b1e79,14,6+2*width),(0x14b1e98,18,6+3*width),
            // scr_itemsys_update_info row IDs in compiled switch tables
            (0x14b4c47,7,3+1*width),(0x14b4c5d,11,3+2*width),(0x14b4c73,15,3+3*width),(0x14b4ca4,8,4+1*width),
            (0x14b4cc0,12,4+2*width),(0x14b4cdc,16,4+3*width),(0x14b4d17,9,5+1*width),(0x14b4d36,13,5+2*width),
            (0x14b4d55,17,5+3*width),(0x14b4d93,10,6+1*width),(0x14b4db2,14,6+2*width),(0x14b4dd1,18,6+3*width),
            // scr_itemsys_update_selectable row IDs in compiled switch tables
            (0x14b8193,7,3+1*width),(0x14b81af,8,4+1*width),(0x14b81cb,9,5+1*width),(0x14b81e7,10,6+1*width),
            (0x14b8203,11,3+2*width),(0x14b8222,12,4+2*width),(0x14b8241,13,5+2*width),(0x14b8260,14,6+2*width),
            (0x14b827f,15,3+3*width),(0x14b829e,16,4+3*width),(0x14b82bd,17,5+3*width),(0x14b82dc,18,6+3*width),
            // Hotbar binding, positioning and the loot row classification.
            (0x12e4dc8,7,3+width),(0x12e5228,11,3+2*width),(0x12e56a8,15,3+3*width),
            (0x12d6827,11,3+2*width),(0x12d68ce,7,3+width),
            // Inventory toggle snapshots and restores the full loot rows.
            (0x144e2fe,11,3+2*width),(0x144e36e,14,2+3*width),
            (0x144ef56,11,3+2*width),(0x144efc3,14,2+3*width),
            // Native pickups, inventory layout, sorting, disconnect and slot compaction.
            (0x14850e7,15,3+3*width),(0x14860e7,11,3+2*width),
            (0x149e801,7,3+width),(0x149f142,11,3+2*width),(0x14a54c3,15,3+3*width),
            (0x146898c,11,3+2*width),(0x14a83b3,11,3+2*width),
            (0x146cfee,7,3+width),(0x146d09c,11,3+2*width),(0x146d142,15,3+3*width),
            // delete_player also resets rowSize separately from clearing the squares.
            (0x146d1dd,11,3+2*width),
            (0x14aaa03,7,3+width),(0x14aaa59,11,3+2*width),(0x14aaaad,15,3+3*width),
            (0x146e30a,7,3+width),(0x146e56e,11,3+2*width),(0x146e7d2,15,3+3*width),
            (0x249dbbc,7,3+width),(0x249dccd,11,3+2*width),(0x249ddde,15,3+3*width),
            (0x14b863d,7,3+width),(0x14b8872,11,3+2*width),(0x14b8aaa,15,3+3*width),
            // Animation of the four equipped skill slots.
            (0x14bc47c,7,3+width),
            // Toybox loadout save and reset use the same rows as live equipment.
            (0x15d1be8,7,3+width),(0x15d21b1,11,3+2*width),(0x15d2a1b,15,3+3*width),
            (0x195c72a,11,3+2*width),(0x195c7f2,15,3+3*width),(0x195c8b7,11,3+2*width),
            // Defeat and victory share the same equipment summary constructor.
            (0x26423eb,7,3+width),(0x264330d,11,3+2*width),(0x2643648,11,3+2*width),
            (0x264456b,15,3+3*width),(0x26448aa,15,3+3*width),
            // Gem comparison tooltip reads the equipped skill before purchase.
            (0x13221a1,7,3+width),
            // Weapon lookup when applying and clearing a gem.
            (0x24f34d8,7,3+width),(0x24f63d1,7,3+width),
            // scr_itemsys_update_strcalc
            (0x14ba14d,15,3+3*width),(0x14ba1fd,11,3+2*width),(0x14ba2b3,7,3+width),
        ];
        foreach(var v in values) if(*(byte*)(module.BaseAddress+v.Offset)!=v.Old) {
            JoinLog($"inventory constant mismatch {v.Offset:X}"); return false;
        }
        int applied=0;
        try {
            foreach(var v in values) {
                WriteOperand(module.BaseAddress+v.Offset,(byte)v.New);
                applied++;
            }
        } catch {
            for(int i=applied-1;i>=0;i--) WriteOperand(module.BaseAddress+values[i].Offset,(byte)values[i].Old);
            throw;
        }
        installedWidth=width;
        try { InstallPartyHud(module.BaseAddress); } catch(Exception e) { StatWarning("party HUD",e); }
        return true;
    }
    private static void WriteOperand(nint address,byte value) {
        if(!VirtualProtect(address,1,0x40,out uint old)) throw new InvalidOperationException("inventory code page unavailable");
        try { *(byte*)address=value; FlushInstructionCache(-1,address,1); }
        finally { VirtualProtect(address,1,old,out _); }
    }
}
