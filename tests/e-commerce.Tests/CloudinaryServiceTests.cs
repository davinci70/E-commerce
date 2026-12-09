namespace e_commerce.Tests;

public class CloudinaryServiceTests
{
    [Fact]
    public void A_versioned_url_with_a_folder_becomes_a_public_id_with_the_folder()
    {
        var publicId = CloudinaryService.ExtractPublicId(
            "https://res.cloudinary.com/demo/image/upload/v1712345678/products/running-shoe.jpg");

        Assert.Equal("products/running-shoe", publicId);
    }

    [Fact]
    public void A_url_without_a_version_keeps_its_folder()
    {
        var publicId = CloudinaryService.ExtractPublicId(
            "https://res.cloudinary.com/demo/image/upload/products/running-shoe.webp");

        Assert.Equal("products/running-shoe", publicId);
    }
}
