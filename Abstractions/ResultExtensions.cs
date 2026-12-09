namespace e_commerce.Abstractions;

public static class ResultExtensions
{
    /// <summary>
    /// Maps a failed <see cref="Result"/> to an RFC 7807 problem response that
    /// carries the real HTTP status code of the error.
    /// </summary>
    public static ObjectResult ToProblem(this Result result)
    {
        if (result.IsSuccess)
            throw new InvalidOperationException("Cannot convert a successful result to a problem response.");

        var statusCode = result.Error.StatusCode ?? StatusCodes.Status500InternalServerError;

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = result.Error.Code,
            Detail = result.Error.Description
        };

        problemDetails.Extensions["errors"] = new[] { result.Error.Code, result.Error.Description };

        return new ObjectResult(problemDetails) { StatusCode = statusCode };
    }
}
