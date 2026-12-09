namespace e_commerce.Helpers;

public static class ImageValidation
{
    public const long MaxFileSizeInBytes = 5 * 1024 * 1024;

    private static readonly HashSet<string> AllowedContentTypes =
        new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };

    /// <summary>Accepts a non-empty JPEG, PNG or WebP image up to 5 MB.</summary>
    public static bool IsValid(IFormFile? file) =>
        file is not null &&
        file.Length is > 0 and <= MaxFileSizeInBytes &&
        AllowedContentTypes.Contains(file.ContentType);
}
