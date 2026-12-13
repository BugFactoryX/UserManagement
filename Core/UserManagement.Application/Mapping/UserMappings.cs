using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using UserManagement.Application.Features.Users.Commands.Add;
using UserManagement.Application.Features.Users.Commands.Update;
using UserManagement.Application.Features.Users.Queries.ExportUsersXml;
using UserManagement.Application.Features.Users.Queries.ExportUsersXml.Xml;
using UserManagement.Application.Features.Users.Queries.GetById;

namespace UserManagement.Application.Mapping;

public static class UserMappings
{
  public static LoginResponse ToLoginResponse(this User user) => new(
    UserId: user.Id,
    UserName: user.Credential.UserName,
    FirstName: user.Profile.FirstName,
    LastName: user.Profile.LastName,
    Email: user.Profile.Email
  )
  {
    CredentialVersion = user.Credential.GetCredentialVersion()
  };

  public static string GetCredentialVersion(this UserCredential credential) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credential.PasswordHash)));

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

  public static UserProfile ToProfile(this UpdateUserCommand src, DateTime utcNow) => new()
  {
    UserId = src.UserId,
    Email = src.Email,
    FirstName = src.FirstName,
    LastName = src.LastName,
    BirthDate = src.BirthDate,
    BirthPlace = src.BirthPlace,
    City = src.City,
    UpdatedAtUtc = utcNow
  };

  public static User ToUser(this AddUserCommand src, string passwordHash, DateTime utcNow) => new()
  {
    Id = src.UserId,
    Credential = new UserCredential
    {
      UserId = src.UserId,
      UserName = src.UserName,
      PasswordHash = passwordHash,
      CreatedAtUtc = utcNow
    },
    Profile = new UserProfile
    {
      UserId = src.UserId,
      Email = src.Email,
      FirstName = src.FirstName,
      LastName = src.LastName,
      BirthDate = src.BirthDate,
      BirthPlace = src.BirthPlace,
      City = src.City,
      UpdatedAtUtc = utcNow
    }
  };

  public static GetUserByIdResponse ToResponse(this User user) => new(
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
