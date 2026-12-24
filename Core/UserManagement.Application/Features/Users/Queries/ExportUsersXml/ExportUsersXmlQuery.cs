namespace UserManagement.Application.Features.Users.Queries.ExportUsersXml;

public sealed record ExportUsersXmlQuery(IReadOnlyList<UserExportRow> Rows)
    : IRequest<Result<ExportFileResult>>;
