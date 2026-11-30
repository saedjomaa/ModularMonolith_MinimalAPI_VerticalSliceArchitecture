using Microsoft.AspNetCore.Routing;

namespace CourseHub.Shared.Endpoints;
/*
 A small interface with a single method, Map. Every slice writes a class that implements it and defines the route, the HTTP method and the authorization inside it.
 */
/// <summary>
/// A Minimal API endpoint belonging to one vertical slice.
/// <paramref name="app"/> is the module's route group (e.g. <c>/courses</c>).
/// </summary>
public interface IEndpoint
{
    void Map(IEndpointRouteBuilder app);
}
