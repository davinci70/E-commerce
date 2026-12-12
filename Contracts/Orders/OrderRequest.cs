namespace e_commerce.Contracts.Orders;

public record OrderRequest(
    int ShippingAddressId,
    List<OrderItemRequest> OrderItems
);
