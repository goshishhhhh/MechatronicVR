using System;
using System.Timers;
using Futurift.Data;
using Futurift.DataSenders;
using Futurift.Extensions;
using Futurift.Options;

namespace Futurift
{
    public class FutuRiftController : IDisposable
    {
        private readonly IDataSender _dataSender;
        private readonly byte[] _buffer = new byte[33];
        private readonly Timer _timer;
        private readonly object _sync = new object();

        private float _pitch;
        private float _roll;
        private bool _disposed;
        private bool _running;
        private volatile string _lastError = string.Empty;

        public bool IsConnected => _dataSender.IsConnected;

        /// <summary>Последняя ошибка отправки (UDP/COM), пустая строка — ошибок не было.</summary>
        public string LastError => _lastError;

        public float Pitch
        {
            get { lock (_sync) return _pitch; }
            set { lock (_sync) _pitch = value.Clamp(-15, 21); }
        }

        public float Roll
        {
            get { lock (_sync) return _roll; }
            set { lock (_sync) _roll = value.Clamp(-18, 18); }
        }

        public void SetAngles(float pitch, float roll)
        {
            lock (_sync)
            {
                _pitch = pitch.Clamp(-15, 21);
                _roll = roll.Clamp(-18, 18);
            }
        }

        public FutuRiftController(IDataSender dataSender, FutuRiftOptions futuRiftOptions = null)
        {
            _dataSender = dataSender;

            _buffer[0] = MSG.SOM;
            _buffer[1] = 33;
            _buffer[2] = 12;
            _buffer[3] = (byte)Flag.OneBlock;

            futuRiftOptions ??= new FutuRiftOptions();
            _timer = new Timer(futuRiftOptions.interval) { AutoReset = true };
            _timer.Elapsed += Timer_Elapsed;
        }

        public void Start()
        {
            lock (_sync)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(FutuRiftController));
                if (_running) return;
                _dataSender.Start();
                _running = true;
                _timer.Start();
            }
        }

        /// <summary>Немедленно отправить нейтральное положение, не дожидаясь следующего тика таймера.</summary>
        public void SendNeutral()
        {
            lock (_sync)
            {
                _pitch = _roll = 0f;
                Send();
            }
        }

        public void Stop()
        {
            lock (_sync)
            {
                if (!_running) return;
                _running = false;
                _timer.Stop();
                _dataSender.Stop();
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                Stop();
                _disposed = true;
                _timer.Elapsed -= Timer_Elapsed;
                _timer.Dispose();
            }
        }

        public void StopAtNeutral()
        {
            lock (_sync)
            {
                SendNeutral();
                Dispose();
            }
        }

        private void Timer_Elapsed(object sender, ElapsedEventArgs e) => Send();

        private void Send()
        {
            // Таймер работает в отдельном потоке: буфер и углы читаем под замком,
            // чтобы кадр Update не разорвал пакет между байтами.
            lock (_sync)
            {
                if (!_running) return;
                byte index = 4;

                Fill(ref index, _pitch);
                Fill(ref index, _roll);

                _buffer[index++] = 0;
                _buffer[index++] = 0;
                _buffer[index++] = 0;
                _buffer[index++] = 0;

                Fill(ref index, FullCRC(_buffer, 1, index));

                _buffer[index++] = MSG.EOM;

                try
                {
                    _dataSender.SendData(_buffer);
                    _lastError = string.Empty;
                }
                catch (Exception exception)
                {
                    // Исключение в фоновом потоке уронило бы всё приложение.
                    _lastError = exception.Message;
                }
            }
        }

        private void Fill(ref byte index, float value)
        {
            var arr = BitConverter.GetBytes(value);
            foreach (var b in arr)
            {
                AddByte(ref index, b);
            }
        }

        private void Fill(ref byte index, ushort value)
        {
            var arr = BitConverter.GetBytes(value);
            foreach (var b in arr)
            {
                AddByte(ref index, b);
            }
        }

        private void AddByte(ref byte index, byte value)
        {
            if (value >= MSG.ESC)
            {
                _buffer[index++] = MSG.ESC;
                _buffer[index++] = (byte)(value - MSG.ESC);
            }
            else
            {
                _buffer[index++] = value;
            }
        }

        private static ushort FullCRC(byte[] p, int start, int end)
        {
            ushort crc = 58005;
            for (var i = start; i < end; i++)
            {
                if (p[i] == MSG.ESC)
                {
                    i++;
                    crc = CRC16(crc, (byte)(p[i] + MSG.ESC));
                }
                else
                {
                    crc = CRC16(crc, p[i]);
                }
            }

            return crc;
        }

        private static ushort CRC16(ushort crc, byte b)
        {
            var num1 = (ushort)(byte.MaxValue & (crc >> 8 ^ b));
            var num2 = (ushort)(num1 ^ (uint)num1 >> 4);
            return (ushort)((crc ^ num2 << 4 ^ num2 >> 3) << 8 ^ (num2 ^ num2 << 5) & byte.MaxValue);
        }
    }
}
