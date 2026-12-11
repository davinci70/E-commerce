namespace e_commerce.Entities;

public class Payment : AuditableEntity
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public decimal Amount { get; set; }
    public string Provider {  get; set; } = string.Empty;
    public bool IsPaid { get; set; }

    /// <summary>
    /// The Stripe PaymentIntent this row was charged through. Without it a paid order
    /// cannot be refunded, and an abandoned attempt cannot be resumed.
    /// </summary>
    public string? PaymentIntentId { get; set; }
    public bool IsRefunded { get; set; }
    public DateTime? RefundedOn { get; set; }

    public Order Order { get; set; } = default!;
}
