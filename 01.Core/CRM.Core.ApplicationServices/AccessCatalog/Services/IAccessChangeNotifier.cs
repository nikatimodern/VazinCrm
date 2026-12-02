namespace CRM.Core.ApplicationServices.AccessCatalog.Services;

public interface IAccessChangeNotifier
{
    Task PublishAsync(string? userId, IReadOnlyList<string>? recipients = null);
}
