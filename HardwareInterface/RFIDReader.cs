namespace HardwareInterface
{
    public class Printer
    {
        private bool _isHardwareAvailable = false;

        public Printer()
        {
            CheckHardware();
        }

        public bool IsHardwareAvailable()
        {
            return _isHardwareAvailable;
        }

        private void CheckHardware()
        {
            _isHardwareAvailable = true;
        }

        public void PrintTestPage()
        {
            if (!_isHardwareAvailable)
            {
                throw new InvalidOperationException("Printer hardware is not available.");
            }

            // Add printer-specific logic here.
        }
    }
}
