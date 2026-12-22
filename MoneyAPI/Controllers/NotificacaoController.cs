using Microsoft.AspNetCore.Mvc;
using MoneyAPI.Data;
using MoneyAPI.Services.Interfaces;
using Swashbuckle.AspNetCore.Annotations;

namespace MoneyAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class NotificacaoController : BaseController
    {
        private readonly Notification _notification;
        private readonly INotificacaoService _service;

        public NotificacaoController(Session session, Notification notification, INotificacaoService service) : base(session)
        {
            _notification = notification;
            _service = service;
        }

        [SwaggerOperation(Summary = "Listar notificações", Description = "Retorna todas as notificações para o usuário autenticado")]
        [ProducesResponseType(200)]
        [ProducesResponseType(401)]
        [HttpGet]
        public IActionResult GetAll()
        {
            if (UsuarioId == null)
                return Unauthorized();

            return Ok(_notification.GetAll(UsuarioId.Value));
        }

        [SwaggerOperation(Summary = "Deletar notificações", Description = "Deleta todas as notificações para o usuário autenticado")]
        [ProducesResponseType(200)]
        [ProducesResponseType(401)]
        [HttpDelete]
        public IActionResult Delete()
        {
            if (UsuarioId == null)
                return Unauthorized();

            _notification.DeleteAll(UsuarioId.Value);
            return Ok();
        }

        [SwaggerOperation(Summary = "Enviar notificações", Description = "Envia notificações")]
        [ProducesResponseType(200)]
        [HttpGet("[action]")]
        public async Task<IActionResult> SendNotification()
        {
            if (UsuarioId == null)
                return Unauthorized();

            if (!IsAdmin)
                return Unauthorized();

            await _service.EnviarNotificacoes();

            return Ok();
        }
    }
}