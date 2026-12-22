using System.Data;
using Hospital.EF.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Hospital.API.Filtter
{
    // Protect the reads that decide whether a write is allowed, including empty ranges.
    public class BusinessTransactionFilter : IAsyncActionFilter
    {
        private readonly ApplicationDbContext context;

        public BusinessTransactionFilter(ApplicationDbContext context)
        {
            this.context = context;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext action, ActionExecutionDelegate next)
        {
            var cancellation = action.HttpContext.RequestAborted;
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellation);
            var result = await next();
            if (result.Exception is DbUpdateConcurrencyException ||
                result.Exception?.GetBaseException() is SqlException { Number: 1205 or 2601 or 2627 or 547 })
            {
                result.ExceptionHandled = true;
                result.Result = new ConflictObjectResult("Conflicting data. Reload the record and retry.");
                return;
            }

            if (result.Exception == null && result.Result is OkObjectResult or OkResult)
                await transaction.CommitAsync(cancellation);
        }
    }
}
