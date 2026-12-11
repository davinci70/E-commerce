namespace e_commerce.Errors;

public class OrderErrors
{
    public static Error NotFound =
        new("Order.NotFound", "No order was found", StatusCodes.Status404NotFound);

    public static Error ShippedOrder =
        new("Order.ShippedOrder", "Order is already shipped and cannot be updated", StatusCodes.Status400BadRequest);

    public static Error DeliveredOrder =
        new("Order.DeliveredOrder", "Order is already delivered and cannot be updated", StatusCodes.Status400BadRequest);

    public static Error CancelledOrder =
        new("Order.CancelledOrder", "Order has been cancelled and cannot be updated", StatusCodes.Status400BadRequest);

    public static Error EmptyOrderItems =
        new("Order.EmptyOrderItems", "Order items should not be empty", StatusCodes.Status400BadRequest);

    public static Error InvalidStatusTransition =
        new("Order.InvalidStatusTransition", "The order cannot move to the requested status", StatusCodes.Status400BadRequest);

    public static Error Forbidden =
        new("Order.Forbidden", "This order belongs to another customer", StatusCodes.Status403Forbidden);

    public static Error CustomerCannotChangeStatus =
        new("Order.CustomerCannotChangeStatus", "Customers can only cancel their own pending orders", StatusCodes.Status403Forbidden);

    public static Error PaidOrderCannotBeModified =
        new("Order.PaidOrderCannotBeModified", "A paid order cannot be edited; cancel it to get the money back", StatusCodes.Status400BadRequest);
}
