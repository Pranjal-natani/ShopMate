using System.ComponentModel.DataAnnotations;

using ShopMate.Server.Contracts.Auth;

namespace ShopMate.Tests.Unit;

public class AuthRequestValidationTests
{
    [Fact]
    public void Valid_login_request_passes()
    {
        Assert.Empty(Validate(new LoginRequest { Email = "owner@example.com", Password = "Password123" }));
    }

    [Theory]
    [InlineData("", "Password123", nameof(LoginRequest.Email))]
    [InlineData("not-an-email", "Password123", nameof(LoginRequest.Email))]
    [InlineData("owner@example.com", "", nameof(LoginRequest.Password))]
    public void Invalid_login_request_fails(string email, string password, string invalidMember)
    {
        List<ValidationResult> errors = Validate(new LoginRequest { Email = email, Password = password });

        Assert.Contains(errors, e => e.MemberNames.Contains(invalidMember));
    }

    [Theory]
    [InlineData("", "staff@example.com", "Password123", nameof(CreateUserRequest.FullName))]
    [InlineData("Ravi", "bad-email", "Password123", nameof(CreateUserRequest.Email))]
    [InlineData("Ravi", "staff@example.com", "Short1", nameof(CreateUserRequest.Password))]
    public void Invalid_create_user_request_fails(string fullName, string email, string password, string invalidMember)
    {
        List<ValidationResult> errors = Validate(new CreateUserRequest { FullName = fullName, Email = email, Password = password });

        Assert.Contains(errors, e => e.MemberNames.Contains(invalidMember));
    }

    [Fact]
    public void Full_name_longer_than_100_characters_fails()
    {
        List<ValidationResult> errors = Validate(new CreateUserRequest
        {
            FullName = new string('a', 101),
            Email = "staff@example.com",
            Password = "Password123"
        });

        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(CreateUserRequest.FullName)));
    }

    private static List<ValidationResult> Validate(object model)
    {
        List<ValidationResult> results = [];
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }
}
