using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Tests.TestSupport;

internal static class FilterHarness
{
    /// <summary>Public controller actions that take an examId or offeringId route value.</summary>
    public static IEnumerable<MethodInfo> ScopedActions() =>
        typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
            .Where(m => m.GetParameters().Any(p => p.Name is "examId" or "offeringId"));

    public static string HttpMethodOf(MethodInfo action) =>
        action.GetCustomAttributes<HttpMethodAttribute>().First().HttpMethods.First();

    public static async Task<IActionResult?> RunAsync(IAccessScopeService access, MethodInfo action, int routeId, string? httpMethod = null)
    {
        var routeKey = action.GetParameters().Any(p => p.Name == "examId") ? "examId" : "offeringId";
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "test"))
        };
        http.Request.Method = httpMethod ?? HttpMethodOf(action);

        var routeData = new RouteData();
        routeData.Values[routeKey] = routeId.ToString();

        var descriptor = new ControllerActionDescriptor
        {
            MethodInfo = action,
            ControllerTypeInfo = action.DeclaringType!.GetTypeInfo(),
            EndpointMetadata = action.GetCustomAttributes(true).Concat(action.DeclaringType!.GetCustomAttributes(true)).ToList()
        };

        var context = new AuthorizationFilterContext(new ActionContext(http, routeData, descriptor), new List<IFilterMetadata>());
        await new ScopeAuthorizationFilter(access).OnAuthorizationAsync(context);
        return context.Result;
    }

    public static int? StatusOf(IActionResult? result) => (result as ObjectResult)?.StatusCode;

    public static string? CodeOf(IActionResult? result) =>
        (result as ObjectResult)?.Value is ProblemDetails p && p.Extensions.TryGetValue("code", out var code) ? code?.ToString() : null;
}
