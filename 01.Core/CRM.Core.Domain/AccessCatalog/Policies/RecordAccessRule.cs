#nullable enable
using System;
using System.Linq.Expressions;

namespace CRM.Core.Domain.AccessCatalog.Policies;

/// <summary>One predicate used both for query filtering and materialized record capabilities.</summary>
public sealed class RecordAccessRule<T>(Expression<Func<T, bool>> filter)
{
    public Expression<Func<T, bool>> Filter { get; } = filter;
    private readonly Lazy<Func<T, bool>> predicate = new(() => filter.Compile());
    public bool Allows(T row) => predicate.Value(row);
}
