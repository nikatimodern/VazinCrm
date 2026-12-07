using System.Collections.Generic;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Abstractions;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveEmployeeProfile;
using CRM.Core.ApplicationServices.HumanResources.Commands.SetHrAccountStatus;
using CRM.Core.ApplicationServices.HumanResources.Commands.ManageHrAccount;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetHrAccountCandidates;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveEmploymentContract;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrOrganizationItem;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrCareerChange;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrWarningDays;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetEmployeeDirectory;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetHrCareerHistory;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetHrOrganizationPage;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetEducationDocument;
using CRM.Core.Domain.HumanResources.Repositories;
using CRM.Infrastructures.Sql.HumanResources.Repositories;
using Microsoft.Extensions.DependencyInjection;
using CRM.EndPoint.FrontEnd.Services.HumanResources;

namespace CRM.EndPoint.FrontEnd.Composition;

internal static class HumanResourcesRegistration
{
    public static IServiceCollection AddHumanResources(this IServiceCollection services)
    {
        services.AddScoped<IHrAccessScopeRepository, HrAccessScopeRepository>();
        services.AddScoped<IHrEmployeeAccess, AdminHrEmployeeAccess>();
        services.AddScoped<IEmployeeDirectoryReadRepository, EmployeeDirectoryReadRepository>();
        services.AddScoped<IHrOrganizationRepository, HrOrganizationRepository>();
        services.AddScoped<IQueryHandler<GetHrOrganizationPageQuery, HrOrganizationPage?>, GetHrOrganizationPageQueryHandler>();
        services.AddScoped<IHrCareerRepository, HrCareerRepository>();
        services.AddScoped<ICommandHandler<SaveHrWarningDaysCommand, EmployeeSaveStatus>, SaveHrWarningDaysCommandHandler>();
        services.AddScoped<ICommandHandler<SaveHrCareerChangeCommand, EmployeeSaveStatus>, SaveHrCareerChangeCommandHandler>();
        services.AddScoped<ICommandHandler<SaveHrOrganizationItemCommand, EmployeeSaveStatus>, SaveHrOrganizationItemCommandHandler>();
        services.AddScoped<IEmployeeProfileRepository, EmployeeProfileRepository>();
        services.AddScoped<IEmploymentContractReadRepository, EmploymentContractReadRepository>();
        services.AddScoped<IQueryHandler<GetEmployeeDirectoryQuery, EmployeeDirectoryPage>, GetEmployeeDirectoryQueryHandler>();
        services.AddScoped<IQueryHandler<GetHrCareerHistoryQuery, EmployeeDirectoryPage?>, GetHrCareerHistoryQueryHandler>();
        services.AddScoped<ICommandHandler<SaveEmployeeProfileCommand, EmployeeSaveResult>, SaveEmployeeProfileCommandHandler>();
        services.AddScoped<ICommandHandler<SetHrAccountStatusCommand, EmployeeSaveStatus>, SetHrAccountStatusCommandHandler>();
        services.AddScoped<ICommandHandler<ManageHrAccountCommand, HrAccountChangeResult>, ManageHrAccountCommandHandler>();
        services.AddScoped<IQueryHandler<GetHrAccountCandidatesQuery, IReadOnlyList<EmployeeAccountCandidate>>, GetHrAccountCandidatesQueryHandler>();
        services.AddScoped<IEmploymentContractWriteRepository, EmploymentContractWriteRepository>();
        services.AddScoped<ICommandHandler<SaveEmploymentContractCommand, ContractSaveResult>, SaveEmploymentContractCommandHandler>();
        services.AddScoped<IQueryHandler<GetEducationDocumentQuery, EmployeeEducationDocument>, GetEducationDocumentQueryHandler>();
        return services;
    }
}
