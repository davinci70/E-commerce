namespace e_commerce.Services.Service;

public class UserService(
    UserManager<ApplicationUser> userManager,
    IRoleService roleService,
    ApplicationDbContext context) : IUserService
{
    private static readonly string[] SortableColumns =
        [nameof(UserResponse.FirstName), nameof(UserResponse.LastName), nameof(UserResponse.Email)];

    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IRoleService _roleService = roleService;
    private readonly ApplicationDbContext _context = context;

    public async Task<Result<PaginatedList<UserResponse>>> GetAllAsync(RequestFilters filters, CancellationToken cancellationToken = default)
    {
        var query = _context.Users
            .AsNoTracking()
            .Select(user => new UserResponse(
                user.Id,
                user.FirstName,
                user.LastName,
                user.Email!,
                user.PhoneNumber!,
                user.IsDisabled,
                _context.UserRoles
                    .Where(userRole => userRole.UserId == user.Id)
                    .Join(_context.Roles, userRole => userRole.RoleId, role => role.Id, (userRole, role) => role.Name!)
                    .ToList()));

        if (!string.IsNullOrWhiteSpace(filters.SearchValue))
        {
            query = query.Where(user =>
                user.FirstName.Contains(filters.SearchValue) ||
                user.LastName.Contains(filters.SearchValue) ||
                user.Email.Contains(filters.SearchValue));
        }

        query = query.ApplySort(filters, SortableColumns);

        var users = await PaginatedList<UserResponse>.CreateAsync(query, filters.PageNumber, filters.PageSize, cancellationToken);

        return Result.Success(users);
    }

    public async Task<Result<UserResponse>> GetAsync(string userId)
    {
        if (await _userManager.FindByIdAsync(userId) is not { } user)
            return Result.Failure<UserResponse>(UserErrors.UserNotFound);

        var userRoles = await _userManager.GetRolesAsync(user);

        var response = (user, userRoles).Adapt<UserResponse>();

        return Result.Success(response);
    }

    public async Task<Result<UserProfileResponse>> GetProfileAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.Users
            .Where(candidate => candidate.Id == userId)
            .ProjectToType<UserProfileResponse>()
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        return user is null
            ? Result.Failure<UserProfileResponse>(UserErrors.UserNotFound)
            : Result.Success(user);
    }

    public async Task<Result> UpdateProfileAsync(string userId, UpdateProfileRequest request, CancellationToken cancellationToken = default)
    {
        var updated = await _userManager.Users
            .Where(user => user.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(user => user.FirstName, request.FirstName)
                    .SetProperty(user => user.LastName, request.LastName),
                cancellationToken);

        return updated == 0 ? Result.Failure(UserErrors.UserNotFound) : Result.Success();
    }

    public async Task<Result> ChangePasswordAsync(string userId, ChangePasswordRequest request)
    {
        if (await _userManager.FindByIdAsync(userId) is not { } user)
            return Result.Failure(UserErrors.UserNotFound);

        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);

        if (result.Succeeded)
        {
            // Sessions that were open before the password changed must not survive it.
            var activeTokens = user.RefreshTokens.Where(token => token.IsActive).ToList();

            foreach (var refreshToken in activeTokens)
                refreshToken.RevokedOn = DateTime.UtcNow;

            if (activeTokens.Count > 0)
                await _userManager.UpdateAsync(user);

            return Result.Success();
        }

        var error = result.Errors.First();

        return Result.Failure(new Error(error.Code, error.Description, StatusCodes.Status400BadRequest));
    }

    public async Task<Result<UserResponse>> AddAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        var isEmailTaken = await _userManager.Users.AnyAsync(user => user.Email == request.Email, cancellationToken);

        if (isEmailTaken)
            return Result.Failure<UserResponse>(UserErrors.DuplicatedEmail);

        var isPhoneTaken = await _userManager.Users.AnyAsync(user => user.PhoneNumber == request.PhoneNumber, cancellationToken);

        if (isPhoneTaken)
            return Result.Failure<UserResponse>(UserErrors.DuplicatedPhoneNumber);

        var allowedRoles = await _roleService.GetAllAsync(cancellationToken: cancellationToken);

        if (request.Roles.Except(allowedRoles.Select(role => role.Name)).Any())
            return Result.Failure<UserResponse>(UserErrors.InvalidRoles);

        var user = request.Adapt<ApplicationUser>();

        var result = await _userManager.CreateAsync(user, request.Password);

        if (result.Succeeded)
        {
            await _userManager.AddToRolesAsync(user, request.Roles);

            var response = (user, request.Roles).Adapt<UserResponse>();

            return Result.Success(response);
        }

        var error = result.Errors.First();

        return Result.Failure<UserResponse>(new Error(error.Code, error.Description, StatusCodes.Status400BadRequest));
    }

    public async Task<Result> UpdateAsync(string id, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        var isEmailTaken = await _userManager.Users.AnyAsync(user => user.Email == request.Email && user.Id != id, cancellationToken);

        if (isEmailTaken)
            return Result.Failure(UserErrors.DuplicatedEmail);

        var isPhoneTaken = await _userManager.Users.AnyAsync(user => user.PhoneNumber == request.PhoneNumber && user.Id != id, cancellationToken);

        if (isPhoneTaken)
            return Result.Failure(UserErrors.DuplicatedPhoneNumber);

        var allowedRoles = await _roleService.GetAllAsync(cancellationToken: cancellationToken);

        if (request.Roles.Except(allowedRoles.Select(role => role.Name)).Any())
            return Result.Failure(UserErrors.InvalidRoles);

        if (await _userManager.FindByIdAsync(id) is not { } user)
            return Result.Failure(UserErrors.UserNotFound);

        user = request.Adapt(user);

        var result = await _userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            var error = result.Errors.First();

            return Result.Failure(new Error(error.Code, error.Description, StatusCodes.Status400BadRequest));
        }

        // Replacing the roles is a two step operation; without a transaction a
        // failure in the second step would leave the user with no roles at all.
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            await _context.UserRoles
                .Where(userRole => userRole.UserId == id)
                .ExecuteDeleteAsync(cancellationToken);

            await _userManager.AddToRolesAsync(user, request.Roles);

            await transaction.CommitAsync(cancellationToken);

            return Result.Success();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<Result> ToggleStatusAsync(string id)
    {
        if (await _userManager.FindByIdAsync(id) is not { } user)
            return Result.Failure(UserErrors.UserNotFound);

        user.IsDisabled = !user.IsDisabled;

        await _context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result> Unlock(string id)
    {
        if (await _userManager.FindByIdAsync(id) is not { } user)
            return Result.Failure(UserErrors.UserNotFound);

        var result = await _userManager.SetLockoutEndDateAsync(user, null);

        if (result.Succeeded)
            return Result.Success();

        var error = result.Errors.First();

        return Result.Failure(new Error(error.Code, error.Description, StatusCodes.Status400BadRequest));
    }
}
