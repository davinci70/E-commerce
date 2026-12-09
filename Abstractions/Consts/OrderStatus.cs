namespace e_commerce.Abstractions.Consts;

public class OrderStatus
{
    public enum enOrderStatus
    {
        Pending,
        Processing,
        Shipped,
        Delivered,
        Cancelled
    }

    /// <summary>
    /// The order lifecycle. Anything not listed here is rejected, so an order can
    /// no longer jump from Delivered back to Pending or leave Cancelled.
    /// </summary>
    public static bool CanTransition(enOrderStatus from, enOrderStatus to) => from switch
    {
        enOrderStatus.Pending => to is enOrderStatus.Processing or enOrderStatus.Cancelled,
        enOrderStatus.Processing => to is enOrderStatus.Shipped or enOrderStatus.Cancelled,
        enOrderStatus.Shipped => to is enOrderStatus.Delivered,
        _ => false
    };

    /// <summary>Statuses that a customer is allowed to set on their own order.</summary>
    public static bool IsCustomerAllowed(enOrderStatus status) => status is enOrderStatus.Cancelled;
}
