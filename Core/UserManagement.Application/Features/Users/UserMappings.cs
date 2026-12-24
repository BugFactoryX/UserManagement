using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using UserManagement.Application.Features.Users.Commands.Create;
using UserManagement.Application.Features.Users.Commands.Update;
using UserManagement.Application.Features.Users.Queries.GetAll;
using UserManagement.Application.Features.Users.Queries.GetById;

namespace UserManagement.Application.Features.Users;

public static class UserMappings
{
  public static GetUsersResponse ToUserListItem(this User user) => new(
  UserId: user.Id,
  UserName: user.Credential.UserName,
  FirstName: user.Profile.FirstName,
  LastName: user.Profile.LastName,
  Email: user.Profile.Email,
  BirthDate: user.Profile.BirthDate,
  BirthPlace: user.Profile.BirthPlace,
  City: user.Profile.City
 );

  public static UserProfile ToProfile(this UpdateUserCommand src) => new()
  {
    UserId = src.UserId,
    Email = src.Email,
    FirstName = src.FirstName,
    LastName = src.LastName,
    BirthDate = src.BirthDate,
    BirthPlace = src.BirthPlace,
    City = src.City
  };

  public static User ToUser(this CreateUserCommand src, string passwordHash) => new()
  {
    Id = src.UserId,
    Credential = new UserCredential
    {
      UserId = src.UserId,
      UserName = src.UserName,
      PasswordHash = passwordHash
    },
    Profile = new UserProfile
    {
      UserId = src.UserId,
      Email = src.Email,
      FirstName = src.FirstName,
      LastName = src.LastName,
      BirthDate = src.BirthDate,
      BirthPlace = src.BirthPlace,
      City = src.City
    }
  };

  public static GetUserByIdResponse ToDetailsResponse(this User user) => new(
    UserId: user.Id,
    UserName: user.Credential.UserName,
    Email: user.Profile.Email,
    FirstName: user.Profile.FirstName,
    LastName: user.Profile.LastName,
    BirthDate: user.Profile.BirthDate,
    BirthPlace: user.Profile.BirthPlace,
    City: user.Profile.City,
    FullName: $"{user.Profile.FirstName} {user.Profile.LastName}",
    ProfileVersion: user.Profile.GetProfileVersion(user.Credential.UserName)
  );

  public static string GetProfileVersion(this UserProfile profile, string userName)
  {
    // Match FileDb's persisted profile values. Password-only writes leave this version unchanged.
    var values = new
    {
      profile.UserId,
      UserName = userName.Trim(),
      Email = profile.Email.Trim(),
      FirstName = profile.FirstName.Trim(),
      LastName = profile.LastName.Trim(),
      profile.BirthDate,
      BirthPlace = profile.BirthPlace.Trim(),
      City = profile.City.Trim()
    };
    return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(values)));
  }
}
