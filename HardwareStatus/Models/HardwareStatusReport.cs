using System;
using System.Collections.Generic;

namespace HardwareStatus.Models
{
    public class HardwareStatusReport
    {
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public bool IsHealthy { get; set; }
        public string[]? SerialPorts { get; set; }
        public Dictionary<string, long>? DriveFreeBytes { get; set; }
        public List<string>? Messages { get; set; }
    }
}
