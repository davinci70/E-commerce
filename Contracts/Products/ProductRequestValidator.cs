namespace e_commerce.Contracts.Products;

public class ProductRequestValidator : AbstractValidator<ProductRequest>
{
    public ProductRequestValidator()
    {
        RuleFor(x => x.Name)
            .Length(3, 200)
            .NotEmpty();

        RuleFor(x => x.Description)
            .Length(3, 2000)
            .NotEmpty();

        RuleFor(x => x.SmallDescription)
            .Length(3, 500)
            .NotEmpty();

        RuleFor(x => x.Price)
            .PrecisionScale(10, 2, true)
            .NotEmpty();

        RuleFor(x => x.Discount)
            .PrecisionScale(10, 2, true)
            .GreaterThanOrEqualTo(0)
            .LessThanOrEqualTo(x => x.Price)
            .WithMessage("The discount cannot be larger than the price");

        RuleFor(x => x.StockQuantity)
            .Must(x => x > 0)
            .WithMessage("Stock quantity should be at least one or more");

        RuleFor(x => x.ThumbnailUrl)
            .Must(ImageValidation.IsValid)
            .WithMessage("The thumbnail must be a JPEG, PNG or WebP image up to 5 MB");

        RuleForEach(x => x.ProductImages)
            .Must(ImageValidation.IsValid)
            .WithMessage("Each image must be a JPEG, PNG or WebP up to 5 MB");
    }
}
