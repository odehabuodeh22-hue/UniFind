using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniFind.Models.Enums;
using UniFind.Services;
using UniFind.ViewModels;

namespace UniFind.Controllers;

public class HomeController : Controller
{
    private readonly HomeFeedService _feed;

    public HomeController(HomeFeedService feed)
    {
        _feed = feed;
    }

    [AllowAnonymous]
    public async Task<IActionResult> Index(string? q, ReportType? tab, int? buildingId, int page = 1) =>
        User.Identity?.IsAuthenticated != true
            ? View("Welcome", await _feed.WelcomeAsync())
            : View(await _feed.FeedAsync(User.GetUserId(), q, tab, buildingId, page));

    [AllowAnonymous, IgnoreAntiforgeryToken]
    public IActionResult Error() => View(500);

    [AllowAnonymous, IgnoreAntiforgeryToken]
    [Route("Home/HttpStatus")]
    public IActionResult HttpStatus(int code = 500)
    {
        var status = code is 403 or 404 or 429 ? code : 500;
        Response.StatusCode = status;
        return View("Error", status);
    }
}
