using Microsoft.AspNetCore.Mvc;

namespace SampleMvcApp.Controllers;

public class HomeController : Controller
{
    public IActionResult Index() => View();
    public IActionResult Error() => View();
}
