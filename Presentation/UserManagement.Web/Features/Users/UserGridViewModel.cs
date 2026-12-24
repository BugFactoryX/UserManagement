namespace UserManagement.Web.Features.Users;

public sealed record UserGridViewModel(Guid UserId,
  string UserName,
  string Email,
  DateOnly BirthDate,
  string BirthPlace,
  string City,
  string FullName
);

