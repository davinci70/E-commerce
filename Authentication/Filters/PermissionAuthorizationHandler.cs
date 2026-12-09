
namespace e_commerce.Authentication.Filters;

public class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity is { IsAuthenticated: true } &&
            context.User.Claims.Any(claim => claim.Value == requirement.Permission && claim.Type == Permissions.Type))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
