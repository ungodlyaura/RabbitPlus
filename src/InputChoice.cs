namespace RabbitSteel.ShopReroll;

// Physical devices use 0..7 for gamepads and 8 for the keyboard. Neither
// these device numbers nor the logical local port are network player IDs.
internal sealed class InputChoice {
    internal const int Keyboard=8;
    private int held;
    internal int Choose(int current,int connected,int active,bool keyPressed) {
        active &= connected & 255;
        int fresh=active & ~held;
        held=active;
        if(keyPressed) return Keyboard;
        for(int i=0;i<Keyboard;i++) if((fresh & (1<<i))!=0) return i;
        if(current>=0 && current<Keyboard && (connected & (1<<current))!=0) return current;
        return Keyboard;
    }
    internal void Reset()=>held=0;
}
