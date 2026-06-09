using HardwareStatus.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace BusTicketing.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class HardwareStatusController : ControllerBase
    {
        private readonly IHardwareStatusService _service;

        public HardwareStatusController(IHardwareStatusService service)
        {
            _service = service;
        }

        [HttpGet("report")]
        public async Task<IActionResult> GetReport()
        {
            var report = await _service.GetReportAsync();
            return Ok(report);
        }
    }
}
