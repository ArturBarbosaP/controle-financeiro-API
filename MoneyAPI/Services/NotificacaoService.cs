using MoneyAPI.Data;
using MoneyAPI.Repositories.Interfaces;
using MoneyAPI.Services.Interfaces;
using System.Text;

namespace MoneyAPI.Services
{
    public class NotificacaoService : INotificacaoService
    {
        private readonly Notification _notification;
        private readonly IUsuarioRepository _usuarioRepository;
        private readonly ILogger<NotificacaoService> _logger;
        private readonly HttpClient _httpClient = new();

        private const string URL_BASE_NTFY = "http://192.168.3.100:8083";
        private const string URL_ICON = "http://192.168.3.100:5442/api/public/dl/twldbQuT";
        private const string TOKEN_NTFY = "tk_l92j639fdha4fyi3v1hpqc5esdcmb";

        public NotificacaoService(IUsuarioRepository usuarioRepository, Notification notification, ILogger<NotificacaoService> logger)
        {
            _usuarioRepository = usuarioRepository;
            _notification = notification;
            _logger = logger;
        }

        public async Task EnviarNotificacoes()
        {
            Dictionary<int, Guid> usuarios = (await _usuarioRepository.GetUsuarios()).ToDictionary(x => x.Id, x => x.ChaveNtfy);

            foreach (var usuario in usuarios)
            {
                try
                {
                    List<string> notificacoes = _notification.GetAll(usuario.Key);
                    await EnviarHttp(notificacoes.Count != 0 ? notificacoes.First() : "Não há pré lançamentos para hoje", string.Join("", notificacoes), usuario.Value);
                    _notification.DeleteAll(usuario.Key);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Erro ao enviar notificação para o usuário {usuarioKey}", usuario.Key);
                }
            }
        }

        private async Task EnviarHttp(string titulo, string corpo, Guid chave)
        {
            string url = $"{URL_BASE_NTFY}/{chave}";

            if (string.IsNullOrWhiteSpace(corpo))
                corpo = titulo;

            using HttpRequestMessage request = new(HttpMethod.Post, url)
            {
                Content = new StringContent(corpo)
            };

            request.Headers.Authorization = new("Bearer", TOKEN_NTFY);
            request.Headers.Add("Title", $"=?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(titulo))}?=");
            request.Headers.Add("Icon", URL_ICON);
            request.Headers.Add("Priority", "3");

            using var response = await _httpClient.SendAsync(request);
            response.EnsureSuccessStatusCode();
        }
    }
}