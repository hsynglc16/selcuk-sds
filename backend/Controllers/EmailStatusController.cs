using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Services.Email;

namespace SelcukSDS.Api.Controllers;

/// <summary>Sistem Admini → Sistem Bilgisi: SMTP (e-posta) yapılandırma durumu. Kullanıcı adı ve şifre hiçbir zaman dönmez.</summary>
[Route("api/system-admin/email-status")]
[Authorize(Policy = Policies.SystemAdmin)]
public sealed class EmailStatusController(IEmailSender email) : ApiControllerBase
{
    [HttpGet]
    public ActionResult<SmtpStatus> Get() => Ok(email.Status);
}
