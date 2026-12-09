namespace e_commerce.Helpers;

public static class EmailBodyBuilder
{
    /// <summary>
    /// Reads a template from the Templates folder next to the compiled application,
    /// so it works the same when the API runs from bin/ or from a publish folder.
    /// </summary>
    public static string GenerateEmailBody(string template, Dictionary<string, string> templateModel)
    {
        var templatePath = Path.Combine(AppContext.BaseDirectory, "Templates", $"{template}.html");

        if (!File.Exists(templatePath))
            throw new FileNotFoundException($"Email template '{template}' was not found at {templatePath}.");

        var body = File.ReadAllText(templatePath);

        foreach (var (key, value) in templateModel)
            body = body.Replace(key, value);

        return body;
    }
}
