using EduPlatform.Application.Content;

namespace EduPlatform.Api.Catalog;

public static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/catalog/courses", async Task<IResult> (
            string? search,
            string? subjectCode,
            int? gradeLevel,
            int? page,
            int? pageSize,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (httpContext.RequestServices.GetService<ICourseCatalogRepository>() is null)
            {
                return Results.Problem(
                    title: "Course catalog is not configured.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            try
            {
                var result = await httpContext.RequestServices.GetRequiredService<CourseCatalogService>()
                    .GetPublishedCoursesAsync(
                        new CourseCatalogQuery(search, subjectCode, gradeLevel, page ?? 1, pageSize ?? 20),
                        cancellationToken);
                return Results.Ok(result);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                return Results.BadRequest(new { message = exception.Message });
            }
        })
        .WithName("GetPublishedCourseCatalog")
        .WithTags("Catalog");

        return endpoints;
    }
}
