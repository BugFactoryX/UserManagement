namespace UserManagement.Tests.Integration.Features.Users.Create.TestData;

public static class CreateUserRequests
{
  public static CreateUserRequest Valid()
    => new(
      UserId: Guid.Empty,
      UserName: "john.doe",
      Email: "john.doe@example.test",
      Password: "StrongPass123!",
      FirstName: "John",
      LastName: "Doe",
      BirthDate: new DateOnly(1995, 1, 15),
      BirthPlace: "Budapest",
      City: "Budapest"
    );
}
