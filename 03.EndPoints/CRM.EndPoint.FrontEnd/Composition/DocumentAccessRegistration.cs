using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.EndPoint.FrontEnd.Security;
using CRM.EndPoint.FrontEnd.Services.Access;
using CRM.Infrastructures.Sql.AccessCatalog;
using Microsoft.Extensions.DependencyInjection;

namespace CRM.EndPoint.FrontEnd.Composition;

internal static class DocumentAccessRegistration
{
    internal static void AddDocumentAccess(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<IAccessSubject, HttpAccessSubject>();
        services.AddScoped<IAccessScopeService, AccessScopeService>();
        services.AddScoped<ISalesDocumentAccess, SalesDocumentAccess>();
        services.AddScoped<IDocumentAccess, DocumentAccessService>();
        services.AddScoped<IDocumentReadAccess>(provider => provider.GetRequiredService<IDocumentAccess>());
        services.AddScoped<DocumentAccessPolicy>();
        services.AddScoped<AccessClientState>();
    }
}
