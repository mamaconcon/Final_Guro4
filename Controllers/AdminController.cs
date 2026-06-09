using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using BusTicketing.Data;
using BusTicketing.DTOs;
using BusTicketing.Models;

namespace BusTicketing.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _db;

        public AdminController(ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<IActionResult> Index()
        {
            var totalTickets = await _db.Tickets.CountAsync();
            var totalSales = await _db.Tickets.SumAsync(t => (decimal?)t.Fare) ?? 0m;

            var routes = await _db.Tickets
                .Include(t => t.FromBarangay).ThenInclude(b => b.Municipality)
                .Include(t => t.ToBarangay).ThenInclude(b => b.Municipality)
                .GroupBy(t => new { From = t.FromBarangay.Municipality.Name, To = t.ToBarangay.Municipality.Name })
                .Select(g => new {
                    From = g.Key.From,
                    To = g.Key.To,
                    Count = g.Count(),
                    Revenue = g.Sum(x => x.Fare)
                })
                .OrderByDescending(x => x.Count)
                .Take(20)
                .ToListAsync();

            var model = new AdminDashboardViewModel
            {
                TotalTickets = totalTickets,
                TotalSales = totalSales,
                TopRoutes = routes.Select(r => new RouteSummary { From = r.From, To = r.To, Tickets = r.Count, Revenue = r.Revenue }).ToList()
            };

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Routes()
        {
            var routePresets = await _db.RoutePresets
                .AsNoTracking()
                .OrderBy(r => r.Label)
                .ToListAsync();

            var model = routePresets.Select(r => new DTOs.RoutePresetDto
            {
                Id = r.Id,
                Label = r.Label,
                FromMunicipality = r.FromMunicipality,
                ToMunicipality = r.ToMunicipality,
                RouteMunicipalities = r.RouteMunicipalities
            }).ToList();

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Conductors()
        {
            var conductors = await _db.Conductors
                .Include(c => c.RoutePreset)
                .AsNoTracking()
                .OrderBy(c => c.Username)
                .Select(c => new ConductorViewModel
                {
                    Id = c.Id,
                    Name = c.Name,
                    Username = c.Username,
                    Password = c.Password,
                    RoutePresetId = c.RoutePresetId ?? 0,
                    RoutePresetLabel = c.RoutePreset != null ? c.RoutePreset.Label : string.Empty
                })
                .ToListAsync();

            return View(conductors);
        }

        [HttpGet]
        public async Task<IActionResult> Tickets(int? selectedConductorId)
        {
            var conductors = await _db.Conductors
                .AsNoTracking()
                .OrderBy(c => c.Name)
                .ToListAsync();

            var ticketQuery = _db.Tickets
                .Include(t => t.FromBarangay).ThenInclude(b => b.Municipality)
                .Include(t => t.ToBarangay).ThenInclude(b => b.Municipality)
                .Include(t => t.Conductor)
                .AsNoTracking();

            if (selectedConductorId.HasValue && selectedConductorId.Value > 0)
            {
                ticketQuery = ticketQuery.Where(t => t.ConductorId == selectedConductorId.Value);
            }

            var tickets = await ticketQuery
                .OrderByDescending(t => t.DateCreated)
                .Select(t => new AdminTicketSummary
                {
                    Id = t.Id,
                    DateCreated = t.DateCreated,
                    FromMunicipality = t.FromBarangay.Municipality.Name,
                    FromBarangay = t.FromBarangay.Name,
                    ToMunicipality = t.ToBarangay.Municipality.Name,
                    ToBarangay = t.ToBarangay.Name,
                    Distance = t.Distance,
                    Fare = t.Fare,
                    ConductorName = t.Conductor != null ? t.Conductor.Name : "N/A"
                })
                .ToListAsync();

            var model = new AdminTicketListViewModel
            {
                Tickets = tickets,
                ConductorOptions = conductors
                    .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name, Selected = selectedConductorId.HasValue && selectedConductorId.Value == c.Id })
                    .Prepend(new SelectListItem { Value = "0", Text = "All conductors", Selected = !selectedConductorId.HasValue || selectedConductorId.Value == 0 })
                    .ToList(),
                SelectedConductorId = selectedConductorId ?? 0
            };

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> CreateConductor()
        {
            ViewBag.RoutePresets = await GetRoutePresetSelectListAsync();
            return View(new ConductorViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateConductor(ConductorViewModel model)
        {
            ViewBag.RoutePresets = await GetRoutePresetSelectListAsync();
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            if (await _db.Conductors.AnyAsync(c => c.Username.ToLower() == model.Username.ToLower()))
            {
                ModelState.AddModelError(nameof(model.Username), "A conductor with this username already exists.");
                return View(model);
            }

            var routePreset = await _db.RoutePresets.FirstOrDefaultAsync(r => r.Id == model.RoutePresetId);
            if (routePreset == null)
            {
                ModelState.AddModelError(nameof(model.RoutePresetId), "Selected route preset was not found.");
                return View(model);
            }

            var fromMunicipality = await _db.Municipalities.FirstOrDefaultAsync(m => m.Name.ToLower() == routePreset.FromMunicipality.ToLower());
            var toMunicipality = await _db.Municipalities.FirstOrDefaultAsync(m => m.Name.ToLower() == routePreset.ToMunicipality.ToLower());
            if (fromMunicipality == null || toMunicipality == null)
            {
                ModelState.AddModelError(string.Empty, "The route preset references a municipality that is not available.");
                return View(model);
            }

            _db.Conductors.Add(new Conductor
            {
                Name = model.Name,
                Username = model.Username,
                Password = model.Password,
                RoutePresetId = routePreset.Id,
                FromMunicipalityId = fromMunicipality.Id,
                ToMunicipalityId = toMunicipality.Id
            });

            await _db.SaveChangesAsync();
            return RedirectToAction(nameof(Conductors));
        }

        [HttpGet]
        public async Task<IActionResult> EditConductor(int id)
        {
            var conductor = await _db.Conductors.FindAsync(id);
            if (conductor == null)
            {
                return NotFound();
            }

            ViewBag.RoutePresets = await GetRoutePresetSelectListAsync();
            return View(new ConductorViewModel
            {
                Id = conductor.Id,
                Name = conductor.Name,
                Username = conductor.Username,
                Password = conductor.Password,
                RoutePresetId = conductor.RoutePresetId ?? 0
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditConductor(ConductorViewModel model)
        {
            ViewBag.RoutePresets = await GetRoutePresetSelectListAsync();
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var conductor = await _db.Conductors.FindAsync(model.Id);
            if (conductor == null)
            {
                return NotFound();
            }

            if (await _db.Conductors.AnyAsync(c => c.Id != model.Id && c.Username.ToLower() == model.Username.ToLower()))
            {
                ModelState.AddModelError(nameof(model.Username), "A conductor with this username already exists.");
                return View(model);
            }

            var routePreset = await _db.RoutePresets.FirstOrDefaultAsync(r => r.Id == model.RoutePresetId);
            if (routePreset == null)
            {
                ModelState.AddModelError(nameof(model.RoutePresetId), "Selected route preset was not found.");
                return View(model);
            }

            var fromMunicipality = await _db.Municipalities.FirstOrDefaultAsync(m => m.Name.ToLower() == routePreset.FromMunicipality.ToLower());
            var toMunicipality = await _db.Municipalities.FirstOrDefaultAsync(m => m.Name.ToLower() == routePreset.ToMunicipality.ToLower());
            if (fromMunicipality == null || toMunicipality == null)
            {
                ModelState.AddModelError(string.Empty, "The route preset references a municipality that is not available.");
                return View(model);
            }

            conductor.Name = model.Name;
            conductor.Username = model.Username;
            conductor.Password = model.Password;
            conductor.RoutePresetId = routePreset.Id;
            conductor.FromMunicipalityId = fromMunicipality.Id;
            conductor.ToMunicipalityId = toMunicipality.Id;

            await _db.SaveChangesAsync();
            return RedirectToAction(nameof(Conductors));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConductor(int id)
        {
            var conductor = await _db.Conductors.FindAsync(id);
            if (conductor != null)
            {
                _db.Conductors.Remove(conductor);
                await _db.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Conductors));
        }

        private async Task<List<SelectListItem>> GetRoutePresetSelectListAsync()
        {
            return await _db.RoutePresets
                .AsNoTracking()
                .OrderBy(r => r.Label)
                .Select(r => new SelectListItem { Value = r.Id.ToString(), Text = r.Label })
                .ToListAsync();
        }

        [HttpGet]
        public IActionResult CreateRoute()
        {
            return View(new DTOs.RoutePresetViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateRoute(DTOs.RoutePresetViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var route = new Models.RoutePreset
            {
                Label = model.Label,
                FromMunicipality = model.FromMunicipality,
                ToMunicipality = model.ToMunicipality,
                RouteMunicipalities = ParseRouteMunicipalities(model.RouteMunicipalities)
            };

            _db.RoutePresets.Add(route);
            await _db.SaveChangesAsync();
            return RedirectToAction(nameof(Routes));
        }

        [HttpGet]
        public async Task<IActionResult> EditRoute(int id)
        {
            var route = await _db.RoutePresets.FindAsync(id);
            if (route == null)
            {
                return NotFound();
            }

            return View(new DTOs.RoutePresetViewModel
            {
                Id = route.Id,
                Label = route.Label,
                FromMunicipality = route.FromMunicipality,
                ToMunicipality = route.ToMunicipality,
                RouteMunicipalities = string.Join(", ", route.RouteMunicipalities)
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditRoute(DTOs.RoutePresetViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var route = await _db.RoutePresets.FindAsync(model.Id);
            if (route == null)
            {
                return NotFound();
            }

            route.Label = model.Label;
            route.FromMunicipality = model.FromMunicipality;
            route.ToMunicipality = model.ToMunicipality;
            route.RouteMunicipalities = ParseRouteMunicipalities(model.RouteMunicipalities);

            await _db.SaveChangesAsync();
            return RedirectToAction(nameof(Routes));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteRoute(int id)
        {
            var route = await _db.RoutePresets.FindAsync(id);
            if (route != null)
            {
                _db.RoutePresets.Remove(route);
                await _db.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Routes));
        }

        private static List<string> ParseRouteMunicipalities(string routeText)
        {
            return routeText
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrEmpty(x))
                .ToList();
        }

        [HttpGet]
        public async Task<IActionResult> ExportSalesCsv()
        {
            var rows = await _db.Tickets
                .Include(t => t.FromBarangay).ThenInclude(b => b.Municipality)
                .Include(t => t.ToBarangay).ThenInclude(b => b.Municipality)
                .OrderBy(t => t.DateCreated)
                .Select(t => new {
                    Date = t.DateCreated,
                    FromMunicipality = t.FromBarangay.Municipality.Name,
                    FromBarangay = t.FromBarangay.Name,
                    ToMunicipality = t.ToBarangay.Municipality.Name,
                    ToBarangay = t.ToBarangay.Name,
                    Distance = t.Distance,
                    Fare = t.Fare
                })
                .ToListAsync();

            var csv = new System.Text.StringBuilder();
            csv.AppendLine("Date,FromMunicipality,FromBarangay,ToMunicipality,ToBarangay,Distance,Fare");
            foreach (var r in rows)
            {
                var line = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5:0.00},{6:0.00}",
                    r.Date.ToString("s"), EscapeCsv(r.FromMunicipality), EscapeCsv(r.FromBarangay), EscapeCsv(r.ToMunicipality), EscapeCsv(r.ToBarangay), r.Distance, r.Fare);
                csv.AppendLine(line);
            }

            var bytes = System.Text.Encoding.UTF8.GetBytes(csv.ToString());
            return File(bytes, "text/csv", "sales_export.csv");
        }

        private static string EscapeCsv(string s)
        {
            if (s == null) return "";
            if (s.Contains(',') || s.Contains('"') || s.Contains('\n'))
            {
                return '"' + s.Replace("\"", "\"\"") + '"';
            }
            return s;
        }
    }

    public class AdminDashboardViewModel
    {
        public int TotalTickets { get; set; }
        public decimal TotalSales { get; set; }
        public List<RouteSummary> TopRoutes { get; set; } = new();
    }

    public class AdminTicketListViewModel
    {
        public List<AdminTicketSummary> Tickets { get; set; } = new();
        public List<SelectListItem> ConductorOptions { get; set; } = new();
        public int SelectedConductorId { get; set; }
    }

    public class AdminTicketSummary
    {
        public int Id { get; set; }
        public DateTime DateCreated { get; set; }
        public string FromMunicipality { get; set; } = string.Empty;
        public string FromBarangay { get; set; } = string.Empty;
        public string ToMunicipality { get; set; } = string.Empty;
        public string ToBarangay { get; set; } = string.Empty;
        public double Distance { get; set; }
        public decimal Fare { get; set; }
        public string ConductorName { get; set; } = string.Empty;
    }

    public class RouteSummary
    {
        public string From { get; set; } = string.Empty;
        public string To { get; set; } = string.Empty;
        public int Tickets { get; set; }
        public decimal Revenue { get; set; }
    }
}
