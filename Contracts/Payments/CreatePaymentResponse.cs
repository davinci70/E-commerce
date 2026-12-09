namespace e_commerce.Contracts.Payments;

/// <summary>The client secret the front end hands to Stripe.js to confirm the payment.</summary>
public record CreatePaymentResponse(string ClientSecret);
