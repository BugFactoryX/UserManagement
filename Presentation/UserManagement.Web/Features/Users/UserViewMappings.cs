using UserManagement.Application.Features.Users.Commands.Create;
using UserManagement.Application.Features.Users.Commands.Update;
using UserManagement.Application.Features.Users.Queries.GetAll;
using UserManagement.Application.Features.Users.Queries.GetById;

namespace UserManagement.Web.Features.Users;

public static class UserViewMappings
{
  public static UserGridViewModel ToUserModel(this GetUsersResponse src) => new(
      UserId: src.UserId,
      UserName: src.UserName,
      Email: src.Email,
      BirthDate: src.BirthDate,
      BirthPlace: src.BirthPlace,
      City: src.City,
      FullName: $"{src.FirstName} {src.LastName}"
  );

  public static UserEditorModel ToUserModel(this GetUserByIdResponse src) => new()
  {
    UserId = src.UserId,
    UserName = src.UserName,
    Email = src.Email,
    FirstName = src.FirstName,
    LastName = src.LastName,
    BirthDate = src.BirthDate,
    BirthPlace = src.BirthPlace,
    City = src.City
  };

  public static UpdateUserCommand ToUpdateUserCommand(this UserEditorModel model, DateOnly birthDate) => new(
      UserId: model.UserId,
      UserName: model.UserName,
      Email: model.Email,
      Password: model.Password,
      FirstName: model.FirstName,
      LastName: model.LastName,
      BirthDate: birthDate,
      BirthPlace: model.BirthPlace,
      City: model.City,
      FullName: $"{model.FirstName} {model.LastName}"
    );

  public static CreateUserCommand ToCreateUserCommand(this UserEditorModel model, DateOnly birthDate) => new(
    UserId: model.UserId,
    UserName: model.UserName,
    Email: model.Email,
    Password: model.Password,
    FirstName: model.FirstName,
    LastName: model.LastName,
    BirthDate: birthDate,
    BirthPlace: model.BirthPlace,
    City: model.City
  );

  public static IReadOnlyList<UserGridViewModel> ToUserModels(this IEnumerable<GetUsersResponse> src)
      => src.Select(x => x.ToUserModel()).ToList();
}
