using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace SampleMvcApp.Controllers
{
    public class DirectoryEntryViewModel
    {
        public string Domain { get; set; } = "";
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public List<string> Tags { get; set; } = new();
        public string SourceSlug { get; set; } = "";
        public string Note { get; set; } = "";
        public string MxHost { get; set; } = "";
        public int? MxPriority { get; set; }
        public string Spf { get; set; } = "";
        public string DkimSelector { get; set; } = "";
        public string Dmarc { get; set; } = "";
        public string RecordType { get; set; } = "";
        public string Host { get; set; } = "";
    }

    public class DirectoryDashboardViewModel
    {
        public string Brand { get; set; } = "Domain Directory";
        public string Resolver { get; set; } = "https://cloudflare-dns.com/dns-query";
        public List<DirectoryEntryViewModel> Entries { get; set; } = new();
        public List<string> AllTags { get; set; } = new();
    }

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
            var vm = new DirectoryDashboardViewModel();
            var filePath = Path.Combine(_env.ContentRootPath, "src", "directory", "entries.json");

            if (System.IO.File.Exists(filePath))
            {
                var json = System.IO.File.ReadAllText(filePath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("brand", out var brandProp) && !string.IsNullOrWhiteSpace(brandProp.GetString()))
                    vm.Brand = brandProp.GetString()!;

                if (root.TryGetProperty("resolver", out var resolverProp) && !string.IsNullOrWhiteSpace(resolverProp.GetString()))
                    vm.Resolver = resolverProp.GetString()!;

                var tagSet = new SortedSet<string>();

                if (root.TryGetProperty("entries", out var entriesProp) && entriesProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var entry in entriesProp.EnumerateArray())
                    {
                        var item = new DirectoryEntryViewModel
                        {
                            Domain = entry.TryGetProperty("domain", out var d) ? d.GetString() ?? "" : "",
                            Title = entry.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "",
                            Description = entry.TryGetProperty("descriptionEn", out var desc) ? desc.GetString() ?? "" : "",
                            SourceSlug = entry.TryGetProperty("sourceSlug", out var s) ? s.GetString() ?? "" : "",
                            Note = entry.TryGetProperty("note", out var n) ? n.GetString() ?? "" : ""
                        };

                        if (entry.TryGetProperty("tags", out var tagsProp) && tagsProp.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var tagEl in tagsProp.EnumerateArray())
                            {
                                var tag = tagEl.GetString()?.Trim();
                                if (!string.IsNullOrEmpty(tag))
                                {
                                    item.Tags.Add(tag);
                                    tagSet.Add(tag);
                                }
                            }
                        }

                        if (entry.TryGetProperty("dnsPlan", out var dns) && dns.ValueKind == JsonValueKind.Object)
                        {
                            item.MxHost = dns.TryGetProperty("mxHost", out var mxh) ? mxh.GetString() ?? "" : "";
                            if (dns.TryGetProperty("mxPriority", out var mxp) && mxp.TryGetInt32(out var prio))
                                item.MxPriority = prio;
                            item.Spf = dns.TryGetProperty("spf", out var spf) ? spf.GetString() ?? "" : "";
                            item.DkimSelector = dns.TryGetProperty("dkimSelector", out var dkim) ? dkim.GetString() ?? "" : "";
                            item.Dmarc = dns.TryGetProperty("dmarc", out var dmarc) ? dmarc.GetString() ?? "" : "";
                            item.RecordType = dns.TryGetProperty("recordType", out var rt) ? rt.GetString() ?? "" : "";
                            item.Host = dns.TryGetProperty("host", out var h) ? h.GetString() ?? "" : "";
                        }

                        vm.Entries.Add(item);
                    }
                }

                vm.AllTags.AddRange(tagSet);
            }

            return View(vm);
        }
    }
}
