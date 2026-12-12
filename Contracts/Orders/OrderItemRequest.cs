namespace e_commerce.Contracts.Orders;

public record OrderItemRequest(
    int ProductId,
    int Quantity
);
