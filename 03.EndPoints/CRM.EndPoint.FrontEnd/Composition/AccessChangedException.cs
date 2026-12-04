using System;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CRM.EndPoint.FrontEnd.Composition;

internal sealed class AccessChangedException : UnauthorizedAccessException;

internal sealed class AccessChangedFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not AccessChangedException) return;
        context.Result = new ForbidResult();
        context.ExceptionHandled = true;
    }
}
