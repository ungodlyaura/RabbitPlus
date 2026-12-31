namespace RabbitSteel.ShopReroll;

internal static class MenuOrder {
    internal static bool Between(double from,double to,double row) =>
        row>Math.Min(from,to)+12 && row<Math.Max(from,to)-12;
}
