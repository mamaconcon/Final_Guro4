using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BusTicketing.Data;
using BusTicketing.DTOs;
using BusTicketing.Models;

namespace BusTicketing.Controllers
{
    public class AuthController : Controller
    {
        private readonly ApplicationDbContext _db;

        public AuthController(ApplicationDbContext db)
        {
            _db = db;
        }

        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            return View(new LoginDto());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginDto model, string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var conductor = await _db.Conductors
                .Include(c => c.FromMunicipality)
                .Include(c => c.ToMunicipality)
                .Include(c => c.RoutePreset)
                .SingleOrDefaultAsync(c => c.Username.ToLower() == model.Username.ToLower() && c.Password == model.Password);

            if (conductor == null)
            {
                ModelState.AddModelError(string.Empty, "Invalid username or password.");
                return View(model);
            }

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, conductor.Name),
                new Claim("ConductorId", conductor.Id.ToString()),
                new Claim("FromMunicipalityId", conductor.FromMunicipalityId.ToString()),
                new Claim("ToMunicipalityId", conductor.ToMunicipalityId.ToString())
            };

            if (conductor.IsAdmin)
            {
                claims.Add(new Claim(ClaimTypes.Role, "Admin"));
            }

            if (conductor.RoutePresetId.HasValue)
            {
                claims.Add(new Claim("AssignedRoutePresetId", conductor.RoutePresetId.Value.ToString()));
            }

            if (!string.IsNullOrWhiteSpace(conductor.RoutePreset?.Label))
            {
                claims.Add(new Claim("AssignedRoutePresetLabel", conductor.RoutePreset.Label));
            }

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            // Admin users should land on the dashboard; others go to ticket creation
            if (conductor.IsAdmin)
            {
                return RedirectToAction("Index", "Admin");
            }

            return RedirectToAction("Create", "Ticket");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Index", "Home");
        }
    }
}
