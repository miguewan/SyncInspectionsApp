using System.Text;
using Newtonsoft.Json;

namespace InspectionUpdaterConsole
{
    internal class Program
    {
        private static readonly HttpClient _httpClient = new();

        public static async Task Main(string[] args)
        {
            DateTime dateFrom;
            DateTime dateTo;
            string siniestro = string.Empty;

            if (args.Length >= 2 &&
                DateTime.TryParse(args[0], out dateFrom) &&
                DateTime.TryParse(args[1], out dateTo))
            {
                siniestro = args.Length > 2 ? args[2] : string.Empty;
            }
            else
            {
                dateFrom = DateTime.Today;
                dateTo = DateTime.Today;
            }

            var result = await UpdateInspectionLocalFromAccident(dateFrom, dateTo, siniestro);
            Console.WriteLine(result);
        }

        public static async Task<string> UpdateInspectionLocalFromAccident(DateTime dateFrom, DateTime dateTo, string accidentNumber)
        {
            var baseUrl = "https://miguewan.cl/api";
            const string accessKey = "chupalo";
            var summary = new List<string>();

            var sqlQuery = $@"
                SELECT DISTINCT NumeroSiniestro, RutTaller, Local, EmpresaId, SiniestroIdentificadorLocalId FROM Inspeccion I 
                    INNER JOIN SiniestroIdentificadorLocal as S on I.SiniestroIdentificadorLocalId = S.Id
                WHERE I.FechaInspeccion >= '{dateFrom:yyyy-MM-dd}' AND I.FechaInspeccion < '{dateTo.AddDays(1):yyyy-MM-dd}'
                    {(string.IsNullOrWhiteSpace(accidentNumber) ? string.Empty : $"AND S.NumeroSiniestro='{accidentNumber}'")}";

            var base64Query = Convert.ToBase64String(Encoding.UTF8.GetBytes(sqlQuery));

            try
            {
                var selectResponse = await _httpClient.PostAsync(
                    $"{baseUrl}/user/execute?access={accessKey}&execute={base64Query}",
                    null);

                if (!selectResponse.IsSuccessStatusCode)
                {
                    Console.Error.WriteLine($"Error in the initial query. StatusCode: {selectResponse.StatusCode}");
                    return "Error in the initial query.";
                }

                var content = await selectResponse.Content.ReadAsStringAsync();
                var rows = JsonConvert.DeserializeObject<List<Dictionary<string, object>>>(content);
                int totalInspections = 0;

                foreach (var row in rows)
                {
                    totalInspections++;

                    long accidentId_old = Convert.ToInt64(row["SiniestroIdentificadorLocalId"]);
                    string? accidentNumber_old = row["NumeroSiniestro"]?.ToString();
                    string? localId_old = row["Local"]?.ToString();
                    string? workshopRut_old = row["RutTaller"]?.ToString()?.Split('-')[0];
                    long companyId_old = Convert.ToInt64(row["EmpresaId"]);

                    var searchRequest = new 
                    {
                        CompanyId = companyId_old,
                        AccidentNumber = accidentNumber_old,
                        WorkshopRut = workshopRut_old
                    };

                    var json = JsonConvert.SerializeObject(searchRequest);
                    var accidentResponse = await _httpClient.PostAsync($"{baseUrl}/accident/repair-tracking", new StringContent(json, Encoding.UTF8, "application/json"));

                    if (!accidentResponse.IsSuccessStatusCode) continue;

                    var accidentContent = await accidentResponse.Content.ReadAsStringAsync();
                    var accidentResult = JsonConvert.DeserializeObject<IList<AccidentRepairTracking>>(accidentContent);

                    if (accidentResult?.Count > 0)
                    {
                        var accidentLocal = accidentResult[0].LocalAsignado;

                        if (!string.IsNullOrWhiteSpace(accidentLocal) &&
                            !string.Equals(accidentLocal, localId_old, StringComparison.OrdinalIgnoreCase))
                        {
                            var updateSql = $"UPDATE Inspeccion SET Local = '{accidentLocal}' WHERE SiniestroIdentificadorLocalId = {accidentId_old} AND Local='{localId_old}'";
                            var updateBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(updateSql));

                            var updateResponse = await _httpClient.PostAsync(
                                $"{baseUrl}/user/execute?access={accessKey}&execute={updateBase64}",
                                null);

                            if (updateResponse.IsSuccessStatusCode)
                            {
                                Console.WriteLine($"Updated Inspection local for accidentNumber {accidentNumber_old} from {localId_old} to {accidentLocal}");
                                summary.Add($"Accident {accidentNumber_old}: {localId_old} -> {accidentLocal}");
                            }
                        }
                    }

                    if (totalInspections % 100 == 0)
                    {
                        var perc = rows.Count > 0 ? (double)totalInspections / rows.Count * 100 : 0;
                        Console.WriteLine($"Checked {totalInspections} of {rows.Count} inspections ({perc:F2}%)");
                    }
                }

                var percentage = totalInspections > 0 ? (double)summary.Count / totalInspections * 100 : 0;

                return summary.Count == 0
                    ? $"No se realizaron actualizaciones. {totalInspections} inspecciones revisadas."
                    : $"Actualizaciones {summary.Count} de {totalInspections} ({percentage:F2}%):\n{string.Join("\n", summary)}";
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Exception: {ex.Message}");
                return "Error while updating inspection locals.";
            }
        }
    }

    public class AccidentRepairTracking
    {
        /// <summary>
        /// Tareas de la AS400
        /// </summary>
        public List<string> Tareas { get; set; }

        /// <summary>
        /// Color Vehículo
        /// </summary>
        public string Color { get; set; }

        /// <summary>
        /// Fecha Estimada de Entrega
        /// </summary>
        public DateTime? FechaEstimadaEntrega { get; set; }

        /// <summary>
        /// Level of Damage Code
        /// </summary>
        public string CodigoNivelDanio { get; set; }

        /// <summary>
        /// Level of Damage
        /// </summary>
        public string NivelDanio { get; set; }

        /// <summary>
        /// Name Of Cause
        /// </summary>
        public string Causal { get; set; }

        /// <summary>
        /// Basal Cause
        /// </summary>
        public string CausaBasal { get; set; }

        /// <summary>
        /// Basal Cause Code
        /// </summary>
        public string CodigoCausaBasal { get; set; }

        /// <summary>
        /// Client Segment
        /// </summary>
        public string SegmentoCliente { get; set; }

        /// <summary>
        /// Requested
        /// </summary>
        public bool Solicitud { get; set; }

        /// <summary>
        /// Date Denounced
        /// </summary>
        public DateTime? FechaDenuncio { get; set; }

        /// <summary>
        /// Marca
        /// </summary>
        public string Marca { get; set; }

        /// <summary>
        /// Modelo
        /// </summary>
        public string Modelo { get; set; }

        /// <summary>
        /// Rut Taller asignado
        /// </summary>
        public string RutTallerAsignado { get; set; }

        /// <summary>
        /// DV Taller asignado
        /// </summary>
        public string DvTallerAsignado { get; set; }

        /// <summary>
        /// Taller Asignado
        /// </summary>
        public string TallerAsignado { get; set; }

        /// <summary>
        /// Dirección del taller asignado
        /// </summary>
        public string TallerAsignadoDireccion { get; set; }

        /// <summary>
        /// Taller Ingreso
        /// </summary>
        public string TallerIngreso { get; set; }

        /// <summary>
        /// Año vehículo
        /// </summary>
        public string AnioFabricacion { get; set; }

        /// <summary>
        /// Alerta
        /// </summary>
        public string Alerta { get; set; }

        /// <summary>
        /// Tiempo en el taller
        /// </summary>
        public DateTime? FechaIngresoTaller { get; set; }

        /// <summary>
        /// Nombre Liquidador
        /// </summary>
        public string NombreLiquidador { get; set; }

        /// <summary>
        /// RUT Liquidador
        /// </summary>
        public string RutLiquidador { get; set; }

        /// <summary>
        /// Documentos Pendientes
        /// </summary>
        public int DocumentosPendientes { get; set; }

        /// <summary>
        /// Bitacora Sistema
        /// </summary>
        public bool BitacoraSistema { get; set; }

        /// <summary>
        /// Fecha Inspeccion
        /// </summary>
        public DateTime? FechaInspeccion { get; set; }

        /// <summary>
        /// Codigo Tipo Vehiculo
        /// </summary>
        public string CodigoTipoVehiculo { get; set; }

        /// <summary>
        /// Codigo Tipo Vehiculo para Filtros marca y modelo
        /// </summary>
        public string CodigoTipoVehiculoFiltros { get; set; }

        /// <summary>
        /// Tipo Vehiculo (LIVIANOS,PESADOS,MOTOS)
        /// </summary>
        public string TipoVehiculo { get; set; }

        /// <summary>
        /// Local Asignado
        /// </summary>
        public string LocalAsignado { get; set; }

        /// <summary>
        /// Local Ingreso
        /// </summary>
        public string LocalIngreso { get; set; }

        /// <summary>
        /// Email Taller Asignado
        /// </summary>
        public string EmailTallerAsignado { get; set; }

        /// <summary>
        /// Telefono Taller Asignado
        /// </summary>
        public string TelefonoTallerAsignado { get; set; }

        /// <summary>
        /// Fecha Envio (yyyy-MM-dd)
        /// </summary>
        public DateTime? FechaEnvio { get; set; }

        /// <summary>
        /// Total Prorrogas
        /// </summary>
        public int TotalProrrogas { get; set; }

        /// <summary>
        /// Estado Enviado (existe tarea 145)
        /// </summary>
        public bool EstadoEnviado145 { get; set; }

        /// <summary>
        /// Numeros de Ordenes emitidas por el accidentNumber
        /// </summary>
        public int NumeroOrdenes { get; set; }

        /// <summary>
        /// Estado Anterior (no aplica para denunciados)
        /// </summary>
        public string EstadoAnterior { get; set; }

        /// <summary>
        /// Fecha Ultimo Cambio Estado
        /// </summary>
        public DateTime? FechaUltimoCambioEstado { get; set; }

        /// <summary>
        /// Emision de orden adicional (solo aplica en estado emision de orden)
        /// </summary>
        public bool EmisionOrdenAdicional { get; set; }

        /// <summary>
        /// Emision de orden adicional (solo aplica en estado emision de orden)
        /// </summary>
        public bool DecretarPerdidaTotalAutorizada { get; set; }

        /// <summary>
        /// true = Liq directo, false = Liq oficial
        /// </summary>
        public bool LiquidadorDirecto { get; set; }
    }
}
