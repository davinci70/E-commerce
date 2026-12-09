using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Tests;

public class ResultExtensionsTests
{
    [Fact]
    public void A_failed_result_keeps_the_status_code_of_its_error()
    {
        var response = Result.Failure(OrderErrors.NotFound).ToProblem();

        Assert.Equal(404, response.StatusCode);
        Assert.Equal(404, ((ProblemDetails)response.Value!).Status);
    }

    [Fact]
    public void A_successful_result_cannot_become_a_problem_response()
    {
        Assert.Throws<InvalidOperationException>(() => Result.Success().ToProblem());
    }
}
