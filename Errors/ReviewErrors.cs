namespace e_commerce.Errors;

public class ReviewErrors
{
    public static Error NotFound =
        new("Review.NotFound", "Review is not found", StatusCodes.Status404NotFound);

    public static Error AlreadyReviewed =
        new("Review.AlreadyReviewed", "You have already reviewed this product", StatusCodes.Status409Conflict);
}
