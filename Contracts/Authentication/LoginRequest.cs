namespace e_commerce.Contracts.Authentication;

public record LoginRequest(
    string Email,
    string Password
    );
