using System;
using System.Linq;
using System.Text;
using System.Threading;

namespace BateriaViper
{
    internal enum Estado { Ok, SinDispositivo, SinRespuesta }

    internal sealed class Lectura
    {
        public Estado Estado;
        public int Porcentaje;     // 0..100
        public int ValorCrudo;     // 0..255 tal como lo manda el mouse
        public bool Cargando;
        public ushort Pid;
        public string Detalle = "";
    }

    /// <summary>
    /// Lee la batería con el protocolo de reportes de 90 bytes de Razer (el que documenta OpenRazer).
    /// Clase 0x07, comando 0x80 = nivel de batería (0-255). Clase 0x07, comando 0x84 = cargando (0/1).
    /// </summary>
    internal sealed class Lector
    {
        public const ushort RazerVid = 0x1532;
        public const ushort PidInalambrico = 0x00E6;
        public const ushort PidCable = 0x00E5;
        static readonly byte[] TransactionIds = { 0x1F, 0x3F, 0xFF };

        string pathOk;
        byte tidOk;
        ushort pidOk;
        readonly object candado = new object();

        static byte[] ArmarReporte(byte tid, byte clase, byte cmd, byte tam)
        {
            var r = new byte[91];          // r[0] = Report ID 0, luego 90 bytes de datos
            r[2] = tid;
            r[6] = tam;
            r[7] = clase;
            r[8] = cmd;
            byte crc = 0;
            for (int i = 3; i < 89; i++) crc ^= r[i];   // XOR de los bytes 2..87 de los datos
            r[89] = crc;
            return r;
        }

        /// <summary>Devuelve los 90 bytes de respuesta o null.</summary>
        static byte[] Consultar(Microsoft.Win32.SafeHandles.SafeFileHandle h, byte tid, byte clase, byte cmd)
        {
            for (int intento = 0; intento < 3; intento++)
            {
                if (!Hid.HidD_SetFeature(h, ArmarReporte(tid, clase, cmd, 0x02), 91)) return null;
                Thread.Sleep(70);
                var buf = new byte[91];
                if (!Hid.HidD_GetFeature(h, buf, 91)) return null;
                var resp = new byte[90];
                Array.Copy(buf, 1, resp, 0, 90);
                byte estado = resp[0];
                if (estado == 0x01) { Thread.Sleep(100); continue; }          // ocupado: reintenta
                if (estado == 0x02 && resp[6] == clase && resp[7] == cmd) return resp;
                return null;                                                   // 0x04 = dormido / sin respuesta, etc.
            }
            return null;
        }

        Lectura Probar(string path, ushort pid, byte[] tids)
        {
            using (var h = Hid.Open(path))
            {
                if (h.IsInvalid) return null;
                foreach (var tid in tids)
                {
                    var r = Consultar(h, tid, 0x07, 0x80);
                    if (r == null) continue;
                    var c = Consultar(h, tid, 0x07, 0x84);
                    pathOk = path; tidOk = tid; pidOk = pid;
                    return new Lectura
                    {
                        Estado = Estado.Ok,
                        ValorCrudo = r[9],
                        Porcentaje = (int)Math.Round(r[9] / 255.0 * 100),
                        Cargando = c != null && c[9] != 0,
                        Pid = pid,
                        Detalle = $"PID={pid:X4} tid=0x{tid:X2}"
                    };
                }
            }
            return null;
        }

        public Lectura Leer()
        {
            lock (candado)
            {
                try
                {
                    // 1) Ruta rápida: la interfaz que ya funcionó
                    if (pathOk != null)
                    {
                        var r = Probar(pathOk, pidOk, new[] { tidOk });
                        if (r != null) return r;
                        pathOk = null;
                    }

                    // 2) Buscar de nuevo. Primero las interfaces del Viper V4 Pro con reporte de 91 bytes.
                    var todos = Hid.Enumerate(RazerVid);
                    var candidatos = todos
                        .OrderBy(i => i.Pid == PidInalambrico ? 0 : i.Pid == PidCable ? 1 : 2)
                        .ThenBy(i => i.FeatureLen == 91 ? 0 : 1)
                        .GroupBy(i => i.Path.ToLowerInvariant()).Select(g => g.First())
                        .ToList();

                    bool hayViper = candidatos.Any(i => i.Pid == PidInalambrico || i.Pid == PidCable);
                    if (!hayViper)
                        return new Lectura { Estado = Estado.SinDispositivo, Detalle = $"No se encontró el receptor ({todos.Count} interfaces Razer)" };

                    foreach (var c in candidatos)
                    {
                        var r = Probar(c.Path, c.Pid, TransactionIds);
                        if (r != null) return r;
                    }
                    return new Lectura { Estado = Estado.SinRespuesta, Detalle = "El receptor está, pero el mouse no respondió (dormido o apagado)" };
                }
                catch (Exception e)
                {
                    return new Lectura { Estado = Estado.SinRespuesta, Detalle = "Error: " + e.Message };
                }
            }
        }

        /// <summary>Texto de diagnóstico para la prueba.</summary>
        public static string Diagnostico()
        {
            var sb = new StringBuilder();
            var lista = Hid.Enumerate(RazerVid);
            sb.AppendLine($"Interfaces Razer encontradas: {lista.Count}");
            foreach (var i in lista)
                sb.AppendLine($"  PID={i.Pid:X4}  UsagePage={i.UsagePage:X4}  Usage={i.Usage:X2}  Feature={i.FeatureLen} bytes");
            return sb.ToString();
        }
    }
}
