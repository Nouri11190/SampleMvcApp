using SampleMvcApp.Models;
using SampleMvcApp.Services;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: DnsConfigFixtureGenerator <output-directory>");
    return 2;
}

var outputDirectory = Path.GetFullPath(args[0]);
var zonesDirectory = Path.Combine(outputDirectory, "zones");
Directory.CreateDirectory(zonesDirectory);

var domain = "example.test";
var records = new[]
{
    new DomainDnsRecord { Name = "@", Type = "MX", Value = "10 mail.example.test", TtlSeconds = 3600 },
    new DomainDnsRecord { Name = "ns1", Type = "A", Value = "192.0.2.53", TtlSeconds = 3600 },
    new DomainDnsRecord { Name = "ns2", Type = "A", Value = "192.0.2.54", TtlSeconds = 3600 },
    new DomainDnsRecord { Name = "mail", Type = "A", Value = "192.0.2.25", TtlSeconds = 3600 },
    new DomainDnsRecord { Name = "www", Type = "CNAME", Value = "example.net", TtlSeconds = 3600 }
};

await File.WriteAllTextAsync(
    Path.Combine(outputDirectory, "Corefile"),
    new CoreDnsCorefileRenderer().Render([domain]));
await File.WriteAllTextAsync(
    Path.Combine(zonesDirectory, domain + ".zone"),
    DnsZoneFileRenderer.Render(domain, records, ["ns1.example.test", "ns2.example.test"]));

return 0;
