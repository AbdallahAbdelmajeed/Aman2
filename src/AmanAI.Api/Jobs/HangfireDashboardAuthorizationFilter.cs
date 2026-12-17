using System.Net;
using Hangfire.AspNetCore;
using Hangfire.Dashboard;

namespace AmanAI.Api.Jobs;

/// <summary>
/// Admins can always open the dashboard. In development, loopback requests can too.
/// </summary>
public class HangfireDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        if (context is not AspNetCoreDashboardContext aspNetCoreContext)
        {
            return false;
        }

        var httpContext = aspNetCoreContext.HttpContext;

        if (httpContext.User.Identity?.IsAuthenticated == true &&
            httpContext.User.IsInRole("Admin"))
        {
            return true;
        }

        var environment = httpContext.RequestServices.GetRequiredService<IHostEnvironment>();
        if (!environment.IsDevelopment())
        {
            return false;
        }

        var remoteIp = httpContext.Connection.RemoteIpAddress;
        return remoteIp is null || IPAddress.IsLoopback(remoteIp);
    }
}
