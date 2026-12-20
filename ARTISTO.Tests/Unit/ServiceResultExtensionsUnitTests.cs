using ARTISTO.Extensions;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace ARTISTO.Tests;

public class ServiceResultExtensionsUnitTests
{
    private sealed class DummyController : ControllerBase;

    [Fact]
    public void ToActionResult_Success_WithoutCallback_ReturnsOkWithValue()
    {
        var controller = new DummyController();
        var result = ServiceResult<string>.Success("payload");

        var actionResult = controller.ToActionResult(result);

        var ok = Assert.IsType<OkObjectResult>(actionResult);
        Assert.Equal("payload", ok.Value);
    }

    [Fact]
    public void ToActionResult_Success_WithCallback_UsesCustomResult()
    {
        var controller = new DummyController();
        var result = ServiceResult<int>.Success(42);

        var actionResult = controller.ToActionResult(
            result,
            id => controller.Created($"/api/items/{id}", id));

        var created = Assert.IsType<CreatedResult>(actionResult);
        Assert.Equal("/api/items/42", created.Location);
        Assert.Equal(42, created.Value);
    }

    [Fact]
    public void ToActionResult_Unauthorized_Returns401WithApiError()
    {
        var controller = new DummyController();
        var result = ServiceResult<string>.Unauthorized("Session expired.");

        var actionResult = controller.ToActionResult(result);

        var unauthorized = Assert.IsType<UnauthorizedObjectResult>(actionResult);
        var error = Assert.IsType<ApiErrorResponse>(unauthorized.Value);
        Assert.Equal("Session expired.", error.Message);
    }

    [Fact]
    public void ToActionResult_NotFound_Returns404WithApiError()
    {
        var controller = new DummyController();
        var result = ServiceResult<string>.NotFound("Item not found.");

        var actionResult = controller.ToActionResult(result);

        var notFound = Assert.IsType<NotFoundObjectResult>(actionResult);
        var error = Assert.IsType<ApiErrorResponse>(notFound.Value);
        Assert.Equal("Item not found.", error.Message);
    }

    [Fact]
    public void ToActionResult_Forbidden_WithoutMessage_ReturnsForbidResult()
    {
        var controller = new DummyController();
        var result = ServiceResult<string>.Forbidden();

        var actionResult = controller.ToActionResult(result);

        Assert.IsType<ForbidResult>(actionResult);
    }

    [Fact]
    public void ToActionResult_Forbidden_WithMessage_Returns403WithApiError()
    {
        var controller = new DummyController();
        var result = ServiceResult<string>.Forbidden("Only the seller can accept.");

        var actionResult = controller.ToActionResult(result);

        var forbidden = Assert.IsType<ObjectResult>(actionResult);
        Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(forbidden.Value);
        Assert.Equal("Only the seller can accept.", error.Message);
    }

    [Fact]
    public void ToActionResult_BadRequest_Returns400WithApiError()
    {
        var controller = new DummyController();
        var result = ServiceResult<string>.BadRequest("Invalid input.");

        var actionResult = controller.ToActionResult(result);

        var badRequest = Assert.IsType<BadRequestObjectResult>(actionResult);
        var error = Assert.IsType<ApiErrorResponse>(badRequest.Value);
        Assert.Equal("Invalid input.", error.Message);
    }

    [Fact]
    public void ToActionResult_Conflict_Returns409WithApiError()
    {
        var controller = new DummyController();
        var result = ServiceResult<string>.Conflict("Already reserved.");

        var actionResult = controller.ToActionResult(result);

        var conflict = Assert.IsType<ConflictObjectResult>(actionResult);
        var error = Assert.IsType<ApiErrorResponse>(conflict.Value);
        Assert.Equal("Already reserved.", error.Message);
    }

    [Fact]
    public void ToActionResult_UnknownStatus_Returns500()
    {
        var controller = new DummyController();
        var result = new ServiceResult<string>(null, (ServiceStatus)999, "Unexpected");

        var actionResult = controller.ToActionResult(result);

        var status = Assert.IsType<StatusCodeResult>(actionResult);
        Assert.Equal(StatusCodes.Status500InternalServerError, status.StatusCode);
    }

    [Fact]
    public void ToActionResult_Error_WithCallback_DoesNotInvokeOnSuccess()
    {
        var controller = new DummyController();
        var result = ServiceResult<int>.Conflict("Already reserved.");
        var callbackCalled = false;

        var actionResult = controller.ToActionResult(
            result,
            id =>
            {
                callbackCalled = true;
                return controller.Created($"/api/items/{id}", id);
            });

        Assert.False(callbackCalled);
        var conflict = Assert.IsType<ConflictObjectResult>(actionResult);
        var error = Assert.IsType<ApiErrorResponse>(conflict.Value);
        Assert.Equal("Already reserved.", error.Message);
    }
}
