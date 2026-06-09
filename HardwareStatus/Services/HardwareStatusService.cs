using HardwareStatus.Interfaces;
using HardwareStatus.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HardwareStatus.Services
{
    public class HardwareStatusService : IHardwareStatusService
    {
        public Task<HardwareStatusReport> GetReportAsync(CancellationToken cancellationToken = default)
        {
            var report = new HardwareStatusReport();
            var messages = new List<string>();

            try
            {
                // Serial ports
                try
                {
                    var ports = SerialPort.GetPortNames();
                    report.SerialPorts = ports;
                    messages.Add($"Found {ports.Length} serial port(s).");
                }
                catch (Exception ex)
                {
                    messages.Add($"Serial ports check failed: {ex.Message}");
                }

                // Drives free space
                try
                {
                    var drives = DriveInfo.GetDrives()
                        .Where(d => d.IsReady)
                        .ToDictionary(d => d.Name, d => d.AvailableFreeSpace);
                    report.DriveFreeBytes = drives;
                    messages.Add($"Found {drives.Count} ready drive(s).");
                }
                catch (Exception ex)
                {
                    messages.Add($"Drive check failed: {ex.Message}");
                }

                // Basic health heuristic
                report.IsHealthy = (report.DriveFreeBytes?.Values.All(b => b > 10_000_000) ?? true);
            }
            catch (Exception ex)
            {
                report.IsHealthy = false;
                messages.Add($"Unknown error collecting hardware status: {ex.Message}");
            }

            report.Messages = messages;
            return Task.FromResult(report);
        }
    }
}
