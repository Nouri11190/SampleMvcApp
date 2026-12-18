using System.ComponentModel.DataAnnotations;

namespace SampleMvcApp.Models;

public sealed class CustomerProfileInput
{
    [Required, StringLength(160, MinimumLength = 2)]
    public string DisplayName { get; set; } = "";

    [Required, EmailAddress, StringLength(320)]
    public string Email { get; set; } = "";

    [Phone, StringLength(32)]
    public string Phone { get; set; } = "";

    [StringLength(160)]
    public string CompanyName { get; set; } = "";
}