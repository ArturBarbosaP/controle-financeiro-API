using MoneyAPI.Models.DTOs;
using MoneyAPI.Models.DTOs.Lancamento;

namespace MoneyAPI.Services.Interfaces
{
    public interface ILancamentoService
    {
        Task<IEnumerable<ResponseLancamentoDto>> GetLancamentosMensalAsync(int usuarioId, int mes, int ano);
        Task<IEnumerable<ResponseLancamentoDto>> GetLancamentosCartao(int usuarioId, DateOnly data, int cartaoId);
        Task<ResponseLancamentoDto> GetLancamentoByIdAsync(int id, int usuarioId);
        Task<decimal> GetSaldoAcumuladoAsync(DateOnly data, int usuarioId);
        Task<IEnumerable<ResponseLancamentoDto>> GetLancamentosPorCategoriaMensalAsync(int usuarioId, int categoriaId, int mes, int ano);
        Task<IEnumerable<GastosPorCategoriaDto>> GetLancamentosGroupByCategoriaMensalAsync(int usuarioId, DateOnly data);
        Task<IEnumerable<GastosPorCategoriaDto>> GetLancamentosGroupByCategoriaAnualAsync(int usuarioId, DateOnly data);
        Task<ResponseDto> CreateAsync(RequestLancamentoDto lancamentoDto, int usuarioId);
        Task<ResponseDto> UpdateAsync(int id, RequestLancamentoDto lancamentoDto, int usuarioId);
        Task<ResponseDto> UpdateFixoAsync(int id, RequestLancamentoDto lancamentoDto, int usuarioId);
        Task<ResponseDto> UpdateParceladoAsync(int id, RequestLancamentoDto lancamentoDto, int usuarioId);
        Task<ResponseDto> DeleteAsync(int id, int usuarioId);
        Task<ResponseDto> DeleteFixoAsync(int id, int usuarioId);
        Task<ResponseDto> DeleteParceladoAsync(int id, int usuarioId);
        Task AlterarPreLancamentoAsync();
        Task<IEnumerable<ResponseLancamentoDto>> PesquisarLancamentosAsync(PesquisaLancamentoDto pesquisaDto, int usuarioId);
    }
}