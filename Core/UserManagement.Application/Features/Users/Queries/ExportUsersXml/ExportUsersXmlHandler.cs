using UserManagement.Application.Features.Users.Queries.ExportUsersXml.Xml;

namespace UserManagement.Application.Features.Users.Queries.ExportUsersXml;

public sealed class ExportUsersXmlHandler : IRequestHandler<ExportUsersXmlQuery, Result<ExportFileResult>>
{
  public Task<Result<ExportFileResult>> Handle(ExportUsersXmlQuery request, CancellationToken ct)
  {
    ct.ThrowIfCancellationRequested();
    if (request.Rows is null || request.Rows.Count == 0)
    {
      return Task.FromResult(Result<ExportFileResult>.Fail(ErrorType.BadRequest, "No rows to export."));
    }

    foreach (var row in request.Rows)
    {
      ct.ThrowIfCancellationRequested();
      if (row is null || !UserInputRules.IsXmlText(row.UserName) || !UserInputRules.IsXmlText(row.Email) ||
          !UserInputRules.IsXmlText(row.BirthPlace) || !UserInputRules.IsXmlText(row.City) ||
          !UserInputRules.IsXmlText(row.FullName))
      {
        return Task.FromResult(Result<ExportFileResult>.Fail(ErrorType.BadRequest,
          "Some user data contains characters that cannot be exported to XML."));
      }
    }

    var payload = request.Rows.ToXml();
    var bytes = XmlUsersExporter.SerializeToUtf8Bytes(payload);
    ct.ThrowIfCancellationRequested();
    var fileName = $"users_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xml";

    return Task.FromResult(Result<ExportFileResult>.Ok(new ExportFileResult(bytes, "application/xml", fileName)));
  }
}
