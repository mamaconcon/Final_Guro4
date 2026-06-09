using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using BusTicketing.Data;
using BusTicketing.DTOs;
using BusTicketing.Models;
using BusTicketing.Services.Interfaces;

namespace BusTicketing.Controllers
{
    [Authorize]
    public class TicketController : Controller
    {
        private readonly ILocationService _locationService;
        private readonly ITicketService _ticketService;
        private readonly ITicketPrinterService _ticketPrinterService;
        private readonly ApplicationDbContext _db;

        public TicketController(ILocationService locationService, ITicketService ticketService, ITicketPrinterService ticketPrinterService, ApplicationDbContext db)
        {
            _locationService = locationService;
            _ticketService = ticketService;
            _ticketPrinterService = ticketPrinterService;
            _db = db;
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            try
            {
                var conductor = await GetCurrentConductorAsync();
                ViewBag.Municipalities = await GetMunicipalityOptionsAsync(conductor);
                ViewBag.RoutePresets = await GetRoutePresetsAsync(conductor);
                ViewBag.AssignedRoute = await GetAssignedRouteLabelAsync(conductor);

                var model = new CreateTicketInputDto();
                if (conductor != null)
                {
                    model.FromMunicipalityId = conductor.FromMunicipalityId;
                    model.ToMunicipalityId = conductor.ToMunicipalityId;
                }

                return View(model);
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", $"Unable to load form: {ex.Message}");
                ViewBag.RoutePresets = await GetRoutePresetsAsync(null);
                ViewBag.Municipalities = (await _locationService.GetAllMunicipalitiesAsync()).Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Name }).ToList();
                return View(new CreateTicketInputDto());
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateTicketInputDto dto)
        {
            var conductor = await GetCurrentConductorAsync();
            await ValidateConductorRouteAsync(dto, conductor);

            try
            {
                if (!ModelState.IsValid)
                {
                    ViewBag.Municipalities = await GetMunicipalityOptionsAsync(conductor);
                    ViewBag.RoutePresets = await GetRoutePresetsAsync(conductor);
                    ViewBag.AssignedRoute = await GetAssignedRouteLabelAsync(conductor);
                    ViewBag.FromBarangays = dto.FromMunicipalityId > 0 ? (await _locationService.GetBarangaysByMunicipalityAsync(dto.FromMunicipalityId)).Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList() : null;
                    ViewBag.ToBarangays = dto.ToMunicipalityId > 0 ? (await _locationService.GetBarangaysByMunicipalityAsync(dto.ToMunicipalityId)).Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList() : null;
                    return View(dto);
                }

                var ticketId = await _ticketService.CreateTicketAsync(dto, conductor?.Id);
                return RedirectToAction(nameof(Receipt), new { id = ticketId });
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", $"Could not create ticket: {ex.Message}");
                ViewBag.Municipalities = await GetMunicipalityOptionsAsync(conductor);
                ViewBag.RoutePresets = await GetRoutePresetsAsync(conductor);
                ViewBag.AssignedRoute = await GetAssignedRouteLabelAsync(conductor);
                ViewBag.FromBarangays = dto.FromMunicipalityId > 0 ? (await _locationService.GetBarangaysByMunicipalityAsync(dto.FromMunicipalityId)).Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList() : null;
                ViewBag.ToBarangays = dto.ToMunicipalityId > 0 ? (await _locationService.GetBarangaysByMunicipalityAsync(dto.ToMunicipalityId)).Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList() : null;
                return View(dto);
            }
        }

        private async Task<Conductor?> GetCurrentConductorAsync()
        {
            if (User?.Identity?.IsAuthenticated != true) return null;
            if (!int.TryParse(User.FindFirst("ConductorId")?.Value, out var conductorId)) return null;
            return await _db.Conductors
                .Include(c => c.FromMunicipality)
                .Include(c => c.ToMunicipality)
                .Include(c => c.RoutePreset)
                .FirstOrDefaultAsync(c => c.Id == conductorId);
        }

        private async Task<List<SelectListItem>> GetMunicipalityOptionsAsync(Conductor? conductor)
        {
            var municipalities = await _locationService.GetAllMunicipalitiesAsync();
            if (conductor == null || conductor.IsAdmin)
            {
                return municipalities.Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Name }).ToList();
            }

            var route = await FindRouteDefinitionForConductorAsync(conductor);
            if (route == null || route.RouteMunicipalities.Count == 0)
            {
                return municipalities.Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Name }).ToList();
            }

            var allowedNames = new HashSet<string>(route.RouteMunicipalities, StringComparer.OrdinalIgnoreCase);
            return municipalities
                .Where(m => allowedNames.Contains(m.Name))
                .Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Name })
                .ToList();
        }

        private async Task ValidateConductorRouteAsync(CreateTicketInputDto dto, Conductor? conductor)
        {
            if (conductor == null || conductor.IsAdmin) return;

            var route = await FindRouteDefinitionForConductorAsync(conductor);
            if (route == null || route.RouteMunicipalities.Count == 0)
            {
                var routeForward = dto.FromMunicipalityId == conductor.FromMunicipalityId && dto.ToMunicipalityId == conductor.ToMunicipalityId;
                var routeReverse = dto.FromMunicipalityId == conductor.ToMunicipalityId && dto.ToMunicipalityId == conductor.FromMunicipalityId;
                if (!routeForward && !routeReverse)
                {
                    ModelState.AddModelError("", "You may only issue tickets for your assigned route.");
                }
                return;
            }

            var municipalities = await _locationService.GetAllMunicipalitiesAsync();
            var municipalityById = municipalities.ToDictionary(m => m.Id, m => m.Name);
            if (!municipalityById.TryGetValue(dto.FromMunicipalityId, out var fromName) || !municipalityById.TryGetValue(dto.ToMunicipalityId, out var toName))
            {
                ModelState.AddModelError("", "Invalid route selection.");
                return;
            }

            var allowedNames = new HashSet<string>(route.RouteMunicipalities, StringComparer.OrdinalIgnoreCase);
            if (!allowedNames.Contains(fromName) || !allowedNames.Contains(toName))
            {
                ModelState.AddModelError("", "You may only issue tickets for your assigned route.");
            }
        }

        private async Task<RoutePresetDto?> FindRouteDefinitionForConductorAsync(Conductor conductor)
        {
            if (conductor.RoutePreset != null)
            {
                return new RoutePresetDto
                {
                    Id = conductor.RoutePreset.Id,
                    Label = conductor.RoutePreset.Label,
                    FromMunicipality = conductor.RoutePreset.FromMunicipality,
                    ToMunicipality = conductor.RoutePreset.ToMunicipality,
                    RouteMunicipalities = conductor.RoutePreset.RouteMunicipalities
                };
            }

            var routeDefinitions = await GetAllRoutePresetsAsync();
            return routeDefinitions.FirstOrDefault(r =>
                string.Equals(r.FromMunicipality, conductor.FromMunicipality?.Name, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(r.ToMunicipality, conductor.ToMunicipality?.Name, StringComparison.OrdinalIgnoreCase))
                ?? routeDefinitions.FirstOrDefault(r =>
                    string.Equals(r.FromMunicipality, conductor.ToMunicipality?.Name, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(r.ToMunicipality, conductor.FromMunicipality?.Name, StringComparison.OrdinalIgnoreCase));
        }

        private async Task<List<RoutePresetDto>> GetRoutePresetsAsync(Conductor? conductor)
        {
            if (conductor == null)
            {
                return await GetAllRoutePresetsAsync();
            }

            var route = await FindRouteDefinitionForConductorAsync(conductor);
            if (route != null)
            {
                return new List<RoutePresetDto>
                {
                    route,
                    new RoutePresetDto
                    {
                        Label = $"{route.ToMunicipality} → {route.FromMunicipality}",
                        FromMunicipality = route.ToMunicipality,
                        ToMunicipality = route.FromMunicipality,
                        RouteMunicipalities = route.RouteMunicipalities.AsEnumerable().Reverse().ToList()
                    }
                };
            }

            return await GetAllRoutePresetsAsync();
        }

        private async Task<string?> GetAssignedRouteLabelAsync(Conductor? conductor)
        {
            if (conductor == null) return null;
            var route = await FindRouteDefinitionForConductorAsync(conductor);
            return route?.Label ?? $"{conductor.FromMunicipality?.Name} → {conductor.ToMunicipality?.Name}";
        }

        private async Task<List<RoutePresetDto>> GetAllRoutePresetsAsync()
        {
            var routeEntities = await _db.RoutePresets
                .AsNoTracking()
                .OrderBy(r => r.Label)
                .ToListAsync();

            if (routeEntities.Any())
            {
                return routeEntities.Select(r => new RoutePresetDto
                {
                    Id = r.Id,
                    Label = r.Label,
                    FromMunicipality = r.FromMunicipality,
                    ToMunicipality = r.ToMunicipality,
                    RouteMunicipalities = r.RouteMunicipalities
                }).ToList();
            }

            return RoutePresetSeedData.GetRouteDefinitions();
        }

        [HttpPost]
        public IActionResult ComputeFare([FromForm] double distance)
        {
            try
            {
                if (distance <= 0) return BadRequest(new { error = "Distance must be greater than 0." });
                var fare = _ticketService.ComputeFare(distance);
                return Json(new { recommendedFare = fare });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> EstimateRoute([FromForm] int fromBarangayId, [FromForm] int toBarangayId)
        {
            try
            {
                if (fromBarangayId <= 0 || toBarangayId <= 0)
                    return BadRequest(new { error = "Both start and end barangays must be selected." });

                var distance = await _ticketService.EstimateDistanceAsync(fromBarangayId, toBarangayId);
                var fare = _ticketService.ComputeFare(distance);

                return Json(new { distance, fare });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> Receipt(int id)
        {
            try
            {
                var ticket = await _ticketService.GetTicketAsync(id);
                if (ticket == null) return NotFound();
                return View(ticket);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Error loading ticket: {ex.Message}");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PrintOnServer(int id)
        {
            try
            {
                var ticket = await _ticketService.GetTicketAsync(id);
                if (ticket == null) return NotFound();

                await _ticketPrinterService.PrintTicketAsync(ticket);
                TempData["ServerPrintSuccess"] = "Ticket sent to the server printer.";
            }
            catch (Exception ex)
            {
                TempData["ServerPrintError"] = $"Server print failed: {ex.Message}";
            }

            return RedirectToAction(nameof(Receipt), new { id });
        }
    }
}