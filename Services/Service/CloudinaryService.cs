using CloudinaryDotNet;
using CloudinaryDotNet.Actions;

namespace e_commerce.Services.Service;

public class CloudinaryService
{
    private readonly Cloudinary _cloudinary;

    public CloudinaryService(IOptions<CloudinarySettings> config)
    {
        var account = new Account(
            config.Value.CloudName,
            config.Value.ApiKey,
            config.Value.ApiSecret
        );

        _cloudinary = new Cloudinary(account);
    }

    public async Task<string> UploadImageAsync(IFormFile file)
    {
        if (!ImageValidation.IsValid(file))
            throw new ArgumentException("Unsupported image. JPEG, PNG or WebP up to 5 MB.", nameof(file));

        await using var stream = file.OpenReadStream();

        var uploadParams = new ImageUploadParams
        {
            File = new FileDescription(file.FileName, stream),
            Transformation = new Transformation().Width(500).Height(500).Crop("fill")
        };

        var uploadResult = await _cloudinary.UploadAsync(uploadParams);

        if (uploadResult.Error is not null)
            throw new InvalidOperationException($"Cloudinary upload failed: {uploadResult.Error.Message}");

        return uploadResult.SecureUrl.ToString();
    }

    public async Task DeleteImageAsync(string imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl))
            throw new ArgumentException("Image URL cannot be null or empty.", nameof(imageUrl));

        var deletionParams = new DeletionParams(ExtractPublicId(imageUrl));

        var deletionResult = await _cloudinary.DestroyAsync(deletionParams);

        if (deletionResult.Error is not null)
            throw new InvalidOperationException($"Cloudinary delete failed: {deletionResult.Error.Message}");
    }

    /// <summary>
    /// Turns .../image/upload/v1712345678/folder/name.jpg into folder/name, which is
    /// the id Cloudinary needs. The previous version kept only the last segment, so
    /// images in folders could never be deleted.
    /// </summary>
    internal static string ExtractPublicId(string imageUrl)
    {
        var segments = new Uri(imageUrl).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        var versionIndex = Array.FindIndex(
            segments,
            segment => segment.Length > 1 &&
                       segment[0] == 'v' &&
                       segment[1..].All(char.IsAsciiDigit));

        var relevant = versionIndex >= 0
            ? segments[(versionIndex + 1)..]
            : segments.Length > 3 ? segments[3..] : segments[^1..];

        var publicId = string.Join('/', relevant);
        var extension = Path.GetExtension(publicId);

        return extension.Length > 0 ? publicId[..^extension.Length] : publicId;
    }
}
