namespace CRM.Core.Domain.AccessCatalog.Repositories;

/// <summary>The verified identity for one request or background operation.</summary>
public interface IAccessSubject
{
    string UserId { get; }
    bool IsAuthenticated { get; }
}
