namespace e_commerce.Contracts.Reviews;

public record ProductRatingResponse(int ProductId, double AverageRate, int ReviewCount);
