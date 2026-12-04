using System;

namespace CRM.Core.Domain.AccessCatalog.Repositories;

/// <summary>A source of information that a recipient must be able to read.</summary>
public sealed record RecordAccessTarget(string Entity, Guid? RecordId = null);
