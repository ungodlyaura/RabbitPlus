namespace RabbitSteel.ShopReroll;

internal static class SkinColors {
    // scr_charselect2_setup_colors appends these after six defaults.
    // Values are GameMaker BGR. Zero leaves the native highlight alone.
    internal static int Border(long palette) => palette switch {
        6 => 0x4545FF, // Adept
        7 => 0xFF62C2, // Master
        8 or 9 => 0x43CBFF, // Challenger and Spellbreaker
        _ => 0
    };
}
