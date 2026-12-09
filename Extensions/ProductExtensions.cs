namespace e_commerce.Extensions;

public static class ProductExtensions
{
    /// <summary>
    /// The price the customer actually pays: list price minus the current discount.
    /// Cart, order and payment all use this so the totals they show agree.
    /// </summary>
    public static decimal EffectivePrice(this Product product) => product.Price - product.Discount;
}
