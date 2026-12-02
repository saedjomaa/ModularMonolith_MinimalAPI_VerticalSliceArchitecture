using CourseHub.Users.Domain;
using Microsoft.AspNetCore.Identity;

namespace CourseHub.UnitTests.Users;

public sealed class ApplicationUserTests
{
    [Fact]
    public void Create_WithValidProfile_StoresProfile() // USR-05
    {
        var result = ApplicationUser.Create("  sara@example.com ", "  Sara Ali ", " 0591234567 ", TestClock.Now);

        result.IsSuccess.ShouldBeTrue();
        var user = result.Value;
        user.Email.ShouldBe("sara@example.com");
        user.UserName.ShouldBe("sara@example.com"); // USR-01: the email is the login name
        user.FullName.ShouldBe("Sara Ali");
        user.PhoneNumber.ShouldBe("0591234567");
        user.RegisteredAt.ShouldBe(TestClock.Now);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutFullName_Fails(string fullName) // USR-05
    {
        var result = ApplicationUser.Create("sara@example.com", fullName, "0591234567", TestClock.Now);

        result.Error.Code.ShouldBe(UserErrors.InvalidFullName.Code);
    }

    [Fact]
    public void Create_WithTooLongFullName_Fails() // USR-05
    {
        var result = ApplicationUser.Create("sara@example.com", new string('a', ApplicationUser.FullNameMaxLength + 1), "0591234567", TestClock.Now);

        result.Error.Code.ShouldBe(UserErrors.InvalidFullName.Code);
    }

    [Fact]
    public void Create_WithoutPhoneNumber_Fails() // USR-05
    {
        var result = ApplicationUser.Create("sara@example.com", "Sara Ali", " ", TestClock.Now);

        result.Error.Code.ShouldBe(UserErrors.InvalidPhoneNumber.Code);
    }

    [Fact]
    public void UpdateProfile_WithValidValues_ChangesProfile() // USR-05
    {
        var user = ApplicationUser.Create("sara@example.com", "Sara Ali", "0591234567", TestClock.Now).Value;

        user.UpdateProfile("Sara A. Ali", "0599999999").IsSuccess.ShouldBeTrue();

        user.FullName.ShouldBe("Sara A. Ali");
        user.PhoneNumber.ShouldBe("0599999999");
    }

    [Fact]
    public void UpdateProfile_WithInvalidValues_KeepsOldProfile() // USR-05
    {
        var user = ApplicationUser.Create("sara@example.com", "Sara Ali", "0591234567", TestClock.Now).Value;

        user.UpdateProfile("", "0599999999").IsFailure.ShouldBeTrue();

        user.FullName.ShouldBe("Sara Ali");
        user.PhoneNumber.ShouldBe("0591234567");
    }

    [Fact]
    public void FromIdentity_DuplicateEmail_IsEmailTaken() // USR-02
    {
        var identity = IdentityResult.Failed(new IdentityErrorDescriber().DuplicateEmail("sara@example.com"));

        UserErrors.FromIdentity(identity).Code.ShouldBe(UserErrors.EmailTaken.Code);
    }

    [Fact]
    public void FromIdentity_WeakPassword_IsFieldErrorOnPassword() // USR-01
    {
        var describer = new IdentityErrorDescriber();
        var identity = IdentityResult.Failed(describer.PasswordTooShort(8), describer.PasswordRequiresDigit());

        var error = UserErrors.FromIdentity(identity);

        error.Code.ShouldBe(UserErrors.IdentityValidation.Code);
        error.FieldErrors.ShouldNotBeNull();
        error.FieldErrors["password"].Length.ShouldBe(2);
    }
}
