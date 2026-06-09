using System.Threading;
using System.Threading.Tasks;

namespace HardwareStatus.Interfaces
{
    public interface IHardwareStatusService
    {
        /// <summary>
        /// Returns a snapshot report of key hardware statuses on the machine.
        /// </summary>
        Task<Models.HardwareStatusReport> GetReportAsync(CancellationToken cancellationToken = default);
    }
}
