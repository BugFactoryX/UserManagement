namespace UserManagement.Tests.Integration.Features.Authentication.Login.TestData;

public static class LoginRequests
{
  public static LoginRequest AdminCredentials() => new(SeedUsers.AdminEmail, SeedUsers.AdminPassword);
  public static LoginRequest Valid() => new(SeedUsers.TestEmail, SeedUsers.TestPassword);

  public static LoginRequest WrongCredentials() => new("wrong-user", "wrong-pass");

}
