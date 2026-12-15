using Microsoft.EntityFrameworkCore;
using MoneyAPI.Data;
using MoneyAPI.Helpers;
using MoneyAPI.Models.DTOs.Lancamento;
using MoneyAPI.Models.Entities;
using MoneyAPI.Repositories.Interfaces;
using System.Text.RegularExpressions;

namespace MoneyAPI.Repositories
{
    public class LancamentoRepository : BaseRepository, ILancamentoRepository
    {
        private readonly ApplicationContext _context;

        public LancamentoRepository(ApplicationContext context) : base(context)
        {
            _context = context;
        }

        public async Task<Lancamento> GetLancamentoById(int id, int usuarioId)
        {
            return await _context.Lancamentos
                .Include(x => x.Conta)
                .Include(x => x.Categoria)
                .Include(x => x.Cartao)
                .Include(x => x.ContaDestino)
                .Where(x => x.UsuarioId == usuarioId)
                .Where(x => x.Id == id)
                .FirstOrDefaultAsync();
        }

        public async Task<IEnumerable<Lancamento>> GetLancamentosMensal(int usuarioId, int mes, int ano)
        {
            DateOnly dataInicio = new(ano, mes, 1);
            DateOnly dataFim = dataInicio.AddMonths(1).AddDays(-1);

            return await _context.Lancamentos
                .Include(x => x.Conta)
                .Include(x => x.Categoria)
                .Include(x => x.Cartao)
                .Include(x => x.ContaDestino)
                .Where(x => x.UsuarioId == usuarioId)
                .Where(x => x.Data >= dataInicio && x.Data <= dataFim)
                .ToListAsync()
                .ContinueWith(t => t.Result
                    .OrderBy(x => x.Data)
                    .ThenBy(x => Utils.ordenacaoPadrao.ContainsKey(x.Tipo) ? Utils.ordenacaoPadrao[x.Tipo] : 99));

        }

        /// <summary>
        /// Uma fatura do cartão (indicado pelo nome na Descrição) na data de fechamento do cartão
        /// </summary>
        /// <param name="descricao"></param>
        /// <param name="data"></param>
        /// <param name="contaId"></param>
        /// <param name="categoriaFaturaId"></param>
        /// <param name="usuarioId"></param>
        /// <returns>Um lançamento da fatura do cartão</returns>
        public async Task<Lancamento> GetLancamentoFaturaCartao(string descricao, DateOnly data, int contaId, int categoriaFaturaId, int usuarioId)
        {
            return await _context.Lancamentos
                .Where(u => u.UsuarioId == usuarioId)
                .Where(l => l.Descricao == descricao
                    && l.Data == data
                    && l.ContaId == contaId
                    && l.CategoriaId == categoriaFaturaId)
                .FirstOrDefaultAsync();
        }

        /// <summary>
        /// Todas as faturas do cartão (indicado pelo nome na Descrição)
        /// </summary>
        /// <param name="descricao"></param>
        /// <param name="contaId"></param>
        /// <param name="categoriaFaturaId"></param>
        /// <param name="usuarioId"></param>
        /// <returns>Lista de lançamentos das faturas existentes para esse cartão</returns>
        public async Task<IEnumerable<Lancamento>> GetLancamentosFaturasCartao(string descricao, int contaId, int categoriaFaturaId, int usuarioId)
        {
            return await _context.Lancamentos
                .Where(u => u.UsuarioId == usuarioId)
                .Where(l => l.Descricao == descricao
                    && l.ContaId == contaId
                    && l.CategoriaId == categoriaFaturaId)
                .ToListAsync();
        }

        public async Task<List<Lancamento>> GetLancamentosFixosByLancamento(Lancamento lancamento, int usuarioId)
        {
            return await _context.Lancamentos
                .Where(u => u.UsuarioId == usuarioId)
                .Where(l => Guid.Equals(l.Identificador, lancamento.Identificador)
                    && l.Data >= lancamento.Data
                    && l.Fixo)
                .ToListAsync();
        }

        public async Task<List<Lancamento>> GetLancamentosParceladosByLancamento(Lancamento lancamento, int usuarioId)
        {
            return await _context.Lancamentos
                .Where(u => u.UsuarioId == usuarioId)
                .Where(l => Guid.Equals(l.Identificador, lancamento.Identificador)
                    && l.Data >= lancamento.Data
                    && Regex.IsMatch(l.Descricao, @"^[0-9]+/[0-9]+"))
                .ToListAsync();
        }

        public async Task<List<Lancamento>> GetLancamentosPreLancamentoOld()
        {
            return await _context.Lancamentos
                .Include(l => l.Conta)
                .Include(l => l.ContaDestino)
                .Where(l => l.PreLancamento && l.Data <= DateOnly.FromDateTime(DateTime.Now))
                .ToListAsync();
        }

        /// <summary>
        /// Todos os lançamentos (menos os parcelados) na fatura do cartão
        /// </summary>
        /// <param name="cartaoId"></param>
        /// <param name="dataInicio"></param>
        /// <param name="dataFim"></param>
        /// <returns>A soma de todos os valores dos lançamentos na fatura do cartão</returns>
        public async Task<decimal> GetLancamentosNaFatura(int cartaoId, DateOnly dataInicio, DateOnly dataFim)
        {
            return await _context.Lancamentos
                .Where(l => l.CartaoId == cartaoId
                    && !Regex.IsMatch(l.Descricao, @"^[0-9]+/[0-9]+")
                    && l.Data >= dataInicio
                    && l.Data < dataFim)
                .SumAsync(l => l.Valor);
        }

        /// <summary>
        /// Todos os lançamentos parcelados na fatura do cartão
        /// </summary>
        /// <param name="cartaoId"></param>
        /// <param name="dataInicio"></param>
        /// <param name="dataFim"></param>
        /// <returns>A soma de todos os valores dos lançamentos parcelados na fatura do cartão</returns>
        public async Task<decimal> GetLancamentosParceladosNaFatura(int cartaoId, DateOnly dataInicio, DateOnly dataFim)
        {
            return await _context.Lancamentos
                .Where(l => l.CartaoId == cartaoId
                    && Regex.IsMatch(l.Descricao, @"^[0-9]+/[0-9]+")
                    && l.Data >= dataInicio
                    && l.Data < dataFim)
                .SumAsync(l => l.Valor);
        }

        public async Task<decimal> GetSaldoAcumulado(DateOnly data, int usuarioId)
        {
            return await _context.Lancamentos
                .Where(u => u.UsuarioId == usuarioId)
                .Where(l => l.Tipo != "Transf."
                    && l.CartaoId == null 
                    && l.Data >= new DateOnly(data.Year, 1, 1)
                    && l.Data <= new DateOnly(data.Year, data.Month, DateTime.DaysInMonth(data.Year, data.Month)))
                .SumAsync(l => l.Valor);
        }

        public async Task<Dictionary<int, decimal>> GetValoresPorCategoriaMensal(int usuarioId, int mes, int ano)
        {
            DateOnly dataInicio = new(ano, mes, 1);
            DateOnly dataFim = dataInicio.AddMonths(1).AddDays(-1);

            return await _context.Lancamentos
                .Where(l => l.UsuarioId == usuarioId
                         && l.Data >= dataInicio
                         && l.Data <= dataFim)
                .GroupBy(l => l.CategoriaId)
                .Select(g => new { CategoriaId = g.Key, Total = g.Sum(l => l.Valor) })
                .ToDictionaryAsync(x => x.CategoriaId, x => x.Total);
        }

        public async Task<decimal> GetValorCategoriaMensal(int usuarioId, int categoriaId, int mes, int ano)
        {
            DateOnly dataInicio = new(ano, mes, 1);
            DateOnly dataFim = dataInicio.AddMonths(1).AddDays(-1);

            return await _context.Lancamentos
                .Where(l => l.UsuarioId == usuarioId
                    && l.Data >= dataInicio
                    && l.Data <= dataFim
                    && l.CategoriaId == categoriaId)
                .SumAsync(l => l.Valor);
        }

        public async Task<IEnumerable<Lancamento>> GetLancamentosPorCategoriaMensal(int usuarioId, int categoriaId, int mes, int ano)
        {
            DateOnly dataInicio = new(ano, mes, 1);
            DateOnly dataFim = dataInicio.AddMonths(1).AddDays(-1);

            return await _context.Lancamentos
                .Include(x => x.Conta)
                .Include(x => x.Categoria)
                .Include(x => x.Cartao)
                .Include(x => x.ContaDestino)
                .Where(l => l.UsuarioId == usuarioId
                    && l.Data >= dataInicio
                    && l.Data <= dataFim
                    && l.CategoriaId == categoriaId)
                .OrderBy(l => l.Data)
                .ToListAsync();
        }

        public async Task<IEnumerable<GastosPorCategoriaDto>> GetLancamentosGroupByCategoriaMensal(int usuarioId, DateOnly data)
        {
            DateOnly dataInicio = new(data.Year, data.Month, 1);
            DateOnly dataFim = dataInicio.AddMonths(1).AddDays(-1);

            return await _context.Lancamentos
                .Include(x => x.Categoria)
                .Where(u => u.UsuarioId == usuarioId)
                .Where(l => l.Data >= dataInicio
                         && l.Data <= dataFim
                         && !l.Categoria.Padrao
                         && l.Categoria.Tipo == "Despesa")
                .GroupBy(x => new { x.Categoria.Nome, x.Categoria.Cor })
                .Select(g => new GastosPorCategoriaDto
                {
                    CategoriaNome = g.Key.Nome,
                    CategoriaCor = g.Key.Cor,
                    ValorTotal = g.Sum(l => l.Valor) * -1
                })
                .OrderByDescending(x => x.ValorTotal)
                .ToListAsync();
        }

        public async Task<IEnumerable<GastosPorCategoriaDto>> GetLancamentosGroupByCategoriaAnual(int usuarioId, DateOnly data)
        {
            return await _context.Lancamentos
                .Include(x => x.Categoria)
                .Where(u => u.UsuarioId == usuarioId)
                .Where(l => l.Data >= new DateOnly(data.Year, 1, 1)
                         && l.Data <= new DateOnly(data.Year, data.Month, DateTime.DaysInMonth(data.Year, data.Month))
                         && !l.Categoria.Padrao
                         && l.Categoria.Tipo == "Despesa")
                .GroupBy(x => new { x.Categoria.Nome, x.Categoria.Cor })
                .Select(g => new GastosPorCategoriaDto
                {
                    CategoriaNome = g.Key.Nome,
                    CategoriaCor = g.Key.Cor,
                    ValorTotal = g.Sum(l => l.Valor) * -1
                })
                .OrderByDescending(x => x.ValorTotal)
                .ToListAsync();
        }

        public async Task<IEnumerable<Lancamento>> GetLancamentosCartao(int usuarioId, int mes, int ano, int cartaoId)
        {
            Cartao? cartao = _context.Cartoes.Where(c => c.Id == cartaoId).FirstOrDefault();

            if (cartao == null)
                return new List<Lancamento>();

            DateOnly dataFim = new DateOnly(ano, mes, cartao.DataFechamento.Day);
            DateOnly dataInicio = dataFim.AddMonths(-1);

            return await _context.Lancamentos
                .Include(x => x.Conta)
                .Include(x => x.Categoria)
                .Include(x => x.Cartao)
                .Include(x => x.ContaDestino)
                .Where(l => l.UsuarioId == usuarioId
                    && l.CartaoId == cartaoId
                    && l.Data >= dataInicio
                    && l.Data < dataFim)
                .OrderBy(x => x.Data)
                .ToListAsync();
        }

        public async Task<IEnumerable<Lancamento>> PesquisarLancamentos(PesquisaLancamentoDto pesquisaDto, int usuarioId)
        {
            var query = _context.Lancamentos
                .Include(x => x.Conta)
                .Include(x => x.Categoria)
                .Include(x => x.Cartao)
                .Include(x => x.ContaDestino)
                .Where(x => x.UsuarioId == usuarioId)
                .AsQueryable();

            if (!pesquisaDto.Id.HasValue)
            {
                if (!string.IsNullOrWhiteSpace(pesquisaDto.Descricao))
                    query = query.Where(l => l.Descricao.Contains(pesquisaDto.Descricao));

                if (!string.IsNullOrWhiteSpace(pesquisaDto.Observacao))
                    query = query.Where(l => l.Observacao!.Contains(pesquisaDto.Observacao));

                if (!string.IsNullOrWhiteSpace(pesquisaDto.Tipo))
                    query = query.Where(l => l.Tipo == pesquisaDto.Tipo);

                if (pesquisaDto.ContaId.HasValue)
                    query = query.Where(l => l.ContaId == pesquisaDto.ContaId);

                if (pesquisaDto.ContaDestinoId.HasValue)
                    query = query.Where(l => l.ContaDestinoId == pesquisaDto.ContaDestinoId);

                if (pesquisaDto.CartaoId.HasValue)
                    query = query.Where(l => l.CartaoId == pesquisaDto.CartaoId);

                if (pesquisaDto.CategoriaId.HasValue)
                    query = query.Where(l => l.CategoriaId == pesquisaDto.CategoriaId);

                if (pesquisaDto.DataInicio.HasValue)
                    query = query.Where(l => l.Data >= pesquisaDto.DataInicio.Value);

                if (pesquisaDto.DataFim.HasValue)
                    query = query.Where(l => l.Data <= pesquisaDto.DataFim.Value);

                if (pesquisaDto.PreLancamento.HasValue)
                    query = query.Where(l => l.PreLancamento == pesquisaDto.PreLancamento.Value);

                if (pesquisaDto.Fixo.HasValue)
                    query = query.Where(l => l.Fixo == pesquisaDto.Fixo.Value);

                if (pesquisaDto.Valor.HasValue)
                    query = query.Where(l => l.Valor == pesquisaDto.Valor.Value);
            }
            else
                query = query.Where(l => l.Id == pesquisaDto.Id);

            return await query.OrderByDescending(l => l.Data).Take(200).ToListAsync();
        }
    }
}