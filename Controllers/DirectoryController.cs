using System.IO;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace SampleMvcApp.Controllers
{
    public class DirectoryController : Controller
    {
        private readonly IWebHostEnvironment _env;

        public DirectoryController(IWebHostEnvironment env)
        {
            _env = env;
        }

        [HttpGet("/directory")]
        public IActionResult Index()
        {
            var filePath = Path.Combine(_env.ContentRootPath, "src", "directory", "entries.json");
            var json = System.IO.File.ReadAllText(filePath);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            ViewData["Brand"] = root.TryGetProperty("brand", out var brandProp)
                ? brandProp.GetString()
                : "Domain Directory";
            ViewData["Resolver"] = root.TryGetProperty("resolver", out var resolverProp)
                ? resolverProp.GetString()
                : "";

            var items = new List<(string Domain, string Title, string Description)>();
            if (root.TryGetProperty("entries", out var entriesProp) && entriesProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in entriesProp.EnumerateArray())
                {
                    var domain = entry.TryGetProperty("domain", out var d) ? d.GetString() ?? "" : "";
                    var title = entry.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                    var desc = entry.TryGetProperty("descriptionEn", out var p) ? p.GetString() ?? "" : "";
                    items.Add((domain, title, desc));
                }
            }

            return View(items);
        }
    }
}
