using AutoMapper;
using MoneyAPI.Data;
using MoneyAPI.Models.DTOs;
using MoneyAPI.Models.DTOs.Lancamento;
using MoneyAPI.Models.Entities;
using MoneyAPI.Repositories.Interfaces;
using MoneyAPI.Services.Interfaces;
using System.Text.RegularExpressions;

namespace MoneyAPI.Services
{
    public class LancamentoService : ILancamentoService
    {
        private readonly ILancamentoRepository _repository;
        private readonly IContaRepository _contaRepository;
        private readonly ICategoriaRepository _categoriaRepository;
        private readonly ICartaoRepository _cartaoRepository;
        private readonly IMapper _mapper;
        private readonly Notification _notification;
        private readonly ILogger<LancamentoService> _logger;

        public LancamentoService(ILancamentoRepository repository, IContaRepository contaRepository, ICategoriaRepository categoriaRepository, ICartaoRepository cartaoRepository, IMapper mapper, Notification notification, ILogger<LancamentoService> logger)
        {
            _repository = repository;
            _contaRepository = contaRepository;
            _categoriaRepository = categoriaRepository;
            _cartaoRepository = cartaoRepository;
            _mapper = mapper;
            _notification = notification;
            _logger = logger;
        }

        public async Task<ResponseDto> CreateAsync(RequestLancamentoDto lancamentoDto, int usuarioId)
        {
            ResponseDto response = new();

            try
            {
                NormalizarLancamento(lancamentoDto);

                Conta conta = await _contaRepository.GetContaById(lancamentoDto.ContaId, usuarioId) ?? throw new NullReferenceException("Conta não encontrada!");
                Categoria categoria = await _categoriaRepository.GetCategoriaByIdTipo(lancamentoDto.CategoriaId, lancamentoDto.Tipo, usuarioId) ?? throw new NullReferenceException("Categoria não encontrada!");
                Cartao? cartao = null;
                Conta? contaDestino = null;
                Categoria? categoriaEstorno = null;

                if (lancamentoDto.CartaoId != null)
                {
                    cartao = await _cartaoRepository.GetCartaoById((int)lancamentoDto.CartaoId, usuarioId) ?? throw new NullReferenceException("Cartão não encontrado!");
                    categoriaEstorno = await _categoriaRepository.GetCategoriaPadraoByNome("Estorno", usuarioId) ?? throw new NullReferenceException("Categoria de Estorno não encontrada!");

                    if (lancamentoDto.Tipo == "Receita" && lancamentoDto.CategoriaId != categoriaEstorno.Id)
                        throw new Exception("Lançamento do tipo Receita não pode ter cartão!");
                }

                if (lancamentoDto.ContaDestinoId != null) //transferencia
                {
                    contaDestino = await _contaRepository.GetContaById((int)lancamentoDto.ContaDestinoId, usuarioId) ?? throw new NullReferenceException("Conta destino não encontrada!");
                    string obs = $"{conta.Nome} -> {contaDestino.Nome}";
                    lancamentoDto.Observacao = lancamentoDto.Observacao != null ? obs + " - " + lancamentoDto.Observacao.TrimStart() : obs;
                }

                if (lancamentoDto.Parcelas != 0) //lancamento parcelado
                {
                    await InsertParcelado(lancamentoDto, usuarioId, conta, contaDestino, cartao);
                }
                else if (lancamentoDto.Fixo) //lancamento fixo
                {
                    await InsertFixo(lancamentoDto, usuarioId, conta, contaDestino, cartao);
                }
                else //lancamento normal
                {
                    Lancamento lancamentoInsert = _mapper.Map<Lancamento>(lancamentoDto);
                    lancamentoInsert.UsuarioId = usuarioId;

                    _repository.Add(lancamentoInsert);

                    if (lancamentoInsert.CartaoId == null) //se o lancamento tiver cartao, atualiza o limite e o valor da fatura
                        AtualizarSaldo(lancamentoInsert.Valor, lancamentoInsert.PreLancamento, conta, contaDestino); //se o lancamento for de transferencia, ja altera o saldo nas duas contas
                    else
                        await AtualizarCartao(lancamentoInsert, cartao!, usuarioId, false);

                    response.Entidade = _mapper.Map<ResponseLancamentoDto>(lancamentoInsert);
                }

                if (!await _repository.SaveChanges())
                    throw new Exception("Não foi possível criar no banco!");

                response.Sucesso = true;
            }
            catch (NullReferenceException ex)
            {
                _logger.LogError(ex, "Erro de NullReferenceException no método {Method} | DTO: {@Entidade} | UsuarioId: {UsuarioId}", nameof(this.CreateAsync), lancamentoDto, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message;
                response.StatusCode = 404;

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro no método {Method} | DTO: {@Entidade} | UsuarioId: {UsuarioId}", nameof(this.CreateAsync), lancamentoDto, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message + "\n" + ex.InnerException;
                response.StatusCode = 500;
            }

            return response;
        }

        public async Task<ResponseDto> UpdateAsync(int id, RequestLancamentoDto lancamentoDto, int usuarioId)
        {
            ResponseDto response = new();

            try
            {
                NormalizarLancamento(lancamentoDto);

                Lancamento lancamento = await _repository.GetLancamentoById(id, usuarioId) ?? throw new NullReferenceException("O lançamento não existe!");

                Conta conta = await _contaRepository.GetContaById(lancamentoDto.ContaId, usuarioId) ?? throw new NullReferenceException("Conta não encontrada!");
                Categoria categoria = await _categoriaRepository.GetCategoriaByIdTipo(lancamentoDto.CategoriaId, lancamentoDto.Tipo, usuarioId) ?? throw new NullReferenceException("Categoria não encontrada!");
                Cartao? cartao = null;
                Conta? contaDestino = null;
                Categoria? categoriaEstorno = null;

                if (lancamentoDto.CartaoId != null)
                {
                    cartao = await _cartaoRepository.GetCartaoById((int)lancamentoDto.CartaoId, usuarioId) ?? throw new NullReferenceException("Cartão não encontrado!");
                    categoriaEstorno = await _categoriaRepository.GetCategoriaPadraoByNome("Estorno", usuarioId) ?? throw new NullReferenceException("Categoria de Estorno não encontrada!");

                    if (lancamentoDto.Tipo == "Receita" && lancamentoDto.CategoriaId != categoriaEstorno.Id)
                        throw new Exception("Lançamento do tipo Receita não pode ter cartão!");
                }

                if (lancamentoDto.ContaDestinoId != null) //transferencia
                {
                    contaDestino = await _contaRepository.GetContaById((int)lancamentoDto.ContaDestinoId, usuarioId) ?? throw new NullReferenceException("Conta destino não encontrada!");
                }

                Categoria catFatura = await _categoriaRepository.GetCategoriaPadraoFatura(usuarioId);
                bool lancamentoFatura = categoria.Id == catFatura.Id ;

                if (lancamentoFatura && lancamento.Observacao == lancamentoDto.Observacao)
                {
                    response.Sucesso = false;
                    response.Erro = "Não é possível alterar o lançamento de fatura!";
                    response.StatusCode = 401;
                    return response;
                }

                if (lancamentoDto.CartaoId == null && lancamento.CartaoId == null)
                {
                    Conta contaOrigemAntiga = lancamento.ContaId == lancamentoDto.ContaId
                        ? conta // não mudou, reaproveita a já buscada
                        : await _contaRepository.GetContaById(lancamento.ContaId, usuarioId) ?? throw new NullReferenceException("Conta antiga não encontrada!");

                    Conta? contaDestinoAntiga = lancamento.ContaDestinoId == null
                        ? null
                        : lancamento.ContaDestinoId == lancamentoDto.ContaDestinoId
                            ? contaDestino // não mudou, reaproveita
                            : await _contaRepository.GetContaById((int)lancamento.ContaDestinoId, usuarioId) ?? throw new NullReferenceException("Conta destino antiga não encontrada!");

                    AtualizarSaldo(lancamento, lancamentoDto, contaOrigemAntiga, conta, contaDestinoAntiga, contaDestino);
                }
                else
                    await AtualizarCartao(lancamento, lancamentoDto, cartao!, conta, usuarioId);

                Lancamento lancamentoUpdate = _mapper.Map(lancamentoDto, lancamento);
                _repository.Update(lancamentoUpdate);

                if (!await _repository.SaveChanges())
                    throw new Exception("Não foi possível atualizar no banco!");

                response.Sucesso = true;
                response.Entidade = _mapper.Map<ResponseLancamentoDto>(lancamentoUpdate);
            }
            catch (NullReferenceException ex)
            {
                _logger.LogError(ex, "Erro de NullReferenceException no método {Method} | ID: {ID} | DTO: {@Entidade} | UsuarioId: {UsuarioId}", nameof(this.UpdateAsync), id, lancamentoDto, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message;
                response.StatusCode = 404;

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro no método {Method} | ID: {ID} | DTO: {@Entidade} | UsuarioId: {UsuarioId}", nameof(this.UpdateAsync), id, lancamentoDto, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message + "\n" + ex.InnerException;
                response.StatusCode = 500;
            }

            return response;
        }

        public async Task<ResponseDto> UpdateFixoAsync(int id, RequestLancamentoDto lancamentoDto, int usuarioId) //pr_AlterarFixo no banco antigo
        {
            ResponseDto response = new();

            try
            {
                NormalizarLancamento(lancamentoDto);

                Lancamento lancamento = await _repository.GetLancamentoById(id, usuarioId) ?? throw new NullReferenceException("O lançamento não existe!");

                if (!lancamento.Fixo)
                {
                    response.Sucesso = false;
                    response.Erro = string.Concat("O lançamento não é Fixo!", lancamentoDto.Fixo ? " Insira um novo lançamento para tornar este lançamento Fixo!" : "");
                    response.StatusCode = 400;
                    return response;
                }

                Conta conta = await _contaRepository.GetContaById(lancamentoDto.ContaId, usuarioId) ?? throw new NullReferenceException("Conta não encontrada!");
                Categoria categoria = await _categoriaRepository.GetCategoriaByIdTipo(lancamentoDto.CategoriaId, lancamentoDto.Tipo, usuarioId) ?? throw new NullReferenceException("Categoria não encontrada!");
                Cartao? cartao = null;
                Conta? contaDestino = null;

                if (lancamentoDto.CartaoId != null)
                {
                    cartao = await _cartaoRepository.GetCartaoById((int)lancamentoDto.CartaoId, usuarioId) ?? throw new NullReferenceException("Cartão não encontrado!");
                }

                if (lancamentoDto.ContaDestinoId != null) //transferencia
                {
                    contaDestino = await _contaRepository.GetContaById((int)lancamentoDto.ContaDestinoId, usuarioId) ?? throw new NullReferenceException("Conta destino não encontrada!");
                }

                List<Lancamento> lancamentos = await _repository.GetLancamentosFixosByLancamento(lancamento, usuarioId);

                if (lancamentos.Count == 0)
                    throw new NullReferenceException("O lançamento não existe!");

                DateOnly dataOriginal = lancamentoDto.Data;
                bool ultimoDiaMes = lancamentoDto.Data.Day == DateTime.DaysInMonth(lancamentoDto.Data.Year, lancamentoDto.Data.Month);
                int mes = 0;

                foreach (Lancamento l in lancamentos)
                {
                    DateOnly novaData = dataOriginal.AddMonths(mes);

                    int dia = ultimoDiaMes
                        ? DateTime.DaysInMonth(novaData.Year, novaData.Month)
                        : Math.Min(dataOriginal.Day, DateTime.DaysInMonth(novaData.Year, novaData.Month)); //caso o dia do mes selecionado for maior que o ultimo dia de algum mes

                    lancamentoDto.Data = new DateOnly(novaData.Year, novaData.Month, dia);

                    CalcularPreLancamento(lancamentoDto);

                    if (lancamentoDto.CartaoId == null && l.CartaoId == null)
                    {
                        Conta contaOrigemAntiga = l.ContaId == lancamentoDto.ContaId
                            ? conta // não mudou, reaproveita a já buscada
                            : await _contaRepository.GetContaById(l.ContaId, usuarioId) ?? throw new NullReferenceException("Conta antiga não encontrada!");

                        Conta? contaDestinoAntiga = l.ContaDestinoId == null
                            ? null
                            : l.ContaDestinoId == lancamentoDto.ContaDestinoId
                                ? contaDestino // não mudou, reaproveita
                                : await _contaRepository.GetContaById((int)l.ContaDestinoId, usuarioId) ?? throw new NullReferenceException("Conta destino antiga não encontrada!");

                        AtualizarSaldo(l, lancamentoDto, contaOrigemAntiga, conta, contaDestinoAntiga, contaDestino);
                    }
                    else
                        await AtualizarCartao(l, lancamentoDto, cartao!, conta, usuarioId);

                    Lancamento lancamentoUpdate = _mapper.Map(lancamentoDto, l);
                    _repository.Update(lancamentoUpdate);

                    mes++;
                }

                if (!await _repository.SaveChanges())
                    throw new Exception("Não foi possível atualizar no banco!");

                response.Sucesso = true;
            }
            catch (NullReferenceException ex)
            {
                _logger.LogError(ex, "Erro de NullReferenceException no método {Method} | ID: {ID} | DTO: {@Entidade} | UsuarioId: {UsuarioId}", nameof(this.UpdateFixoAsync), id, lancamentoDto, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message;
                response.StatusCode = 404;

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro no método {Method} | ID: {ID} | DTO: {@Entidade} | UsuarioId: {UsuarioId}", nameof(this.UpdateFixoAsync), id, lancamentoDto, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message + "\n" + ex.InnerException;
                response.StatusCode = 500;
            }

            return response;
        }

        public async Task<ResponseDto> UpdateParceladoAsync(int id, RequestLancamentoDto lancamentoDto, int usuarioId)
        {
            ResponseDto response = new();

            try
            {
                NormalizarLancamento(lancamentoDto);

                Lancamento lancamento = await _repository.GetLancamentoById(id, usuarioId) ?? throw new NullReferenceException("O lançamento não existe!");

                if (!Regex.IsMatch(lancamento.Descricao, @"^[0-9]+/[0-9]+"))
                {
                    response.Sucesso = false;
                    response.Erro = "O lançamento não é parcelado!";
                    response.StatusCode = 400;
                    return response;
                }

                Conta conta = await _contaRepository.GetContaById(lancamentoDto.ContaId, usuarioId) ?? throw new NullReferenceException("Conta não encontrada!");
                Categoria categoria = await _categoriaRepository.GetCategoriaByIdTipo(lancamentoDto.CategoriaId, lancamentoDto.Tipo, usuarioId) ?? throw new NullReferenceException("Categoria não encontrada!");
                Cartao? cartao = null;
                Conta? contaDestino = null;

                if (lancamentoDto.CartaoId != null)
                {
                    cartao = await _cartaoRepository.GetCartaoById((int)lancamentoDto.CartaoId, usuarioId) ?? throw new NullReferenceException("Cartão não encontrado!");
                }

                if (lancamentoDto.ContaDestinoId != null) //transferencia
                {
                    contaDestino = await _contaRepository.GetContaById((int)lancamentoDto.ContaDestinoId, usuarioId) ?? throw new NullReferenceException("Conta destino não encontrada!");
                }

                List<Lancamento> lancamentos = await _repository.GetLancamentosParceladosByLancamento(lancamento, usuarioId);

                if (lancamentos.Count == 0)
                    throw new NullReferenceException("O lançamento não existe!");

                DateOnly dataOriginal = lancamentoDto.Data;
                bool ultimoDiaMes = lancamentoDto.Data.Day == DateTime.DaysInMonth(lancamentoDto.Data.Year, lancamentoDto.Data.Month);
                int mes = 0;

                foreach (Lancamento l in lancamentos)
                {
                    DateOnly novaData = dataOriginal.AddMonths(mes);

                    int dia = ultimoDiaMes
                        ? DateTime.DaysInMonth(novaData.Year, novaData.Month)
                        : Math.Min(dataOriginal.Day, DateTime.DaysInMonth(novaData.Year, novaData.Month)); //caso o dia do mes selecionado for maior que o ultimo dia de algum mes

                    lancamentoDto.Data = new DateOnly(novaData.Year, novaData.Month, dia);

                    CalcularPreLancamento(lancamentoDto);

                    if (lancamentoDto.CartaoId == null && l.CartaoId == null)
                    {
                        Conta contaOrigemAntiga = l.ContaId == lancamentoDto.ContaId
                            ? conta // não mudou, reaproveita a já buscada
                            : await _contaRepository.GetContaById(l.ContaId, usuarioId) ?? throw new NullReferenceException("Conta antiga não encontrada!");

                        Conta? contaDestinoAntiga = l.ContaDestinoId == null
                            ? null
                            : l.ContaDestinoId == lancamentoDto.ContaDestinoId
                                ? contaDestino // não mudou, reaproveita
                                : await _contaRepository.GetContaById((int)l.ContaDestinoId, usuarioId) ?? throw new NullReferenceException("Conta destino antiga não encontrada!");

                        AtualizarSaldo(l, lancamentoDto, contaOrigemAntiga, conta, contaDestinoAntiga, contaDestino);
                    }
                    else
                        await AtualizarCartao(l, lancamentoDto, cartao!, conta, usuarioId);

                    Lancamento lancamentoUpdate = _mapper.Map(lancamentoDto, l);
                    _repository.Update(lancamentoUpdate);

                    mes++;
                }

                if (!await _repository.SaveChanges())
                    throw new Exception("Não foi possível atualizar no banco!");

                response.Sucesso = true;
            }
            catch (NullReferenceException ex)
            {
                _logger.LogError(ex, "Erro de NullReferenceException no método {Method} | ID: {ID} | DTO: {@Entidade} | UsuarioId: {UsuarioId}", nameof(this.UpdateParceladoAsync), id, lancamentoDto, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message;
                response.StatusCode = 404;

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro no método {Method} | ID: {ID} | DTO: {@Entidade} | UsuarioId: {UsuarioId}", nameof(this.UpdateParceladoAsync), id, lancamentoDto, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message + "\n" + ex.InnerException;
                response.StatusCode = 500;
            }

            return response;
        }

        public async Task<ResponseDto> DeleteAsync(int id, int usuarioId)
        {
            ResponseDto response = new();

            try
            {
                Lancamento lancamento = await _repository.GetLancamentoById(id, usuarioId) ?? throw new NullReferenceException("O lançamento não existe!");
                
                Conta conta = await _contaRepository.GetContaById(lancamento.ContaId, usuarioId) ?? throw new NullReferenceException("Conta não encontrada!");
                
                Cartao? cartao = lancamento.CartaoId != null ? await _cartaoRepository.GetCartaoById((int)lancamento.CartaoId, usuarioId) ?? throw new NullReferenceException("Cartão não encontrado!") : null;
                Conta? contaDestino = lancamento.ContaDestinoId != null ? await _contaRepository.GetContaById((int)lancamento.ContaDestinoId, usuarioId) ?? throw new NullReferenceException("Conta destino não encontrada!") : null;

                bool parcelado = Regex.IsMatch(lancamento.Descricao, @"^[0-9]+/[0-9]+");

                if (cartao == null) //apenas voltar com o valor do lancamento pro saldo
                    AtualizarSaldo(contaDestino == null ? lancamento.Valor * -1 : lancamento.Valor, lancamento.PreLancamento, conta, contaDestino); //mantendo o valor pra lancamento de transferencia
                else
                    await AtualizarCartao(lancamento, cartao, usuarioId, parcelado, true);

                _repository.Delete(lancamento);

                if (!await _repository.SaveChanges())
                    throw new Exception("Não foi possível excluir no banco!");

                response.Sucesso = true;
            }
            catch (NullReferenceException ex)
            {
                _logger.LogError(ex, "Erro de NullReferenceException no método {Method} | ID: {ID} | UsuarioId: {UsuarioId}", nameof(this.DeleteAsync), id, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message;
                response.StatusCode = 404;

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro no método {Method} | DTO: {@Entidade} | UsuarioId: {UsuarioId}", nameof(this.DeleteAsync), id, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message + "\n" + ex.InnerException;
                response.StatusCode = 500;
            }

            return response;
        }

        public async Task<ResponseDto> DeleteFixoAsync(int id, int usuarioId)
        {
            ResponseDto response = new();

            try
            {
                Lancamento lancamento = await _repository.GetLancamentoById(id, usuarioId) ?? throw new NullReferenceException("O lançamento não existe!");

                if (!lancamento.Fixo)
                {
                    response.Sucesso = false;
                    response.Erro = "O lançamento não é Fixo!";
                    response.StatusCode = 400;
                    return response;
                }

                Conta conta = await _contaRepository.GetContaById(lancamento.ContaId, usuarioId) ?? throw new NullReferenceException("Conta não encontrada!");

                Cartao? cartao = lancamento.CartaoId != null ? await _cartaoRepository.GetCartaoById((int)lancamento.CartaoId, usuarioId) ?? throw new NullReferenceException("Cartão não encontrado!") : null;
                Conta? contaDestino = lancamento.ContaDestinoId != null ? await _contaRepository.GetContaById((int)lancamento.ContaDestinoId, usuarioId) ?? throw new NullReferenceException("Conta destino não encontrada!") : null;

                List<Lancamento> lancamentos = await _repository.GetLancamentosFixosByLancamento(lancamento, usuarioId);

                if (lancamentos.Count == 0)
                    throw new NullReferenceException("O lançamento não existe!");

                foreach (Lancamento l in lancamentos)
                {
                    if (cartao == null) //apenas voltar com o valor do lancamento pro saldo
                        AtualizarSaldo(contaDestino == null ? l.Valor * -1 : l.Valor, l.PreLancamento, conta, contaDestino); //mantendo o valor pra lancamento de transferencia
                    else
                        await AtualizarCartao(l, cartao, usuarioId, false, true);

                    _repository.Delete(l);
                }

                if (!await _repository.SaveChanges())
                    throw new Exception("Não foi possível excluir no banco!");

                response.Sucesso = true;
            }
            catch (NullReferenceException ex)
            {
                _logger.LogError(ex, "Erro de NullReferenceException no método {Method} | ID: {ID} | UsuarioId: {UsuarioId}", nameof(this.DeleteFixoAsync), id, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message;
                response.StatusCode = 404;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro no método {Method} | ID: {ID} | UsuarioId: {UsuarioId}", nameof(this.DeleteFixoAsync), id, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message + "\n" + ex.InnerException;
                response.StatusCode = 500;
            }

            return response;
        }

        public async Task<ResponseDto> DeleteParceladoAsync(int id, int usuarioId)
        {
            ResponseDto response = new();

            try
            {
                Lancamento lancamento = await _repository.GetLancamentoById(id, usuarioId) ?? throw new NullReferenceException("O lançamento não existe!");

                if (!Regex.IsMatch(lancamento.Descricao, @"^[0-9]+/[0-9]+"))
                {
                    response.Sucesso = false;
                    response.Erro = "O lançamento não é parcelado!";
                    response.StatusCode = 400;
                    return response;
                }

                Conta conta = await _contaRepository.GetContaById(lancamento.ContaId, usuarioId) ?? throw new NullReferenceException("Conta não encontrada!");

                Cartao? cartao = lancamento.CartaoId != null ? await _cartaoRepository.GetCartaoById((int)lancamento.CartaoId, usuarioId) ?? throw new NullReferenceException("Cartão não encontrado!") : null;
                Conta? contaDestino = lancamento.ContaDestinoId != null ? await _contaRepository.GetContaById((int)lancamento.ContaDestinoId, usuarioId) ?? throw new NullReferenceException("Conta destino não encontrada!") : null;

                List<Lancamento> lancamentos = await _repository.GetLancamentosParceladosByLancamento(lancamento, usuarioId);

                if (lancamentos.Count == 0)
                    throw new NullReferenceException("O lançamento não existe!");

                foreach (Lancamento l in lancamentos)
                {
                    if (cartao == null) //apenas voltar com o valor do lancamento pro saldo
                        AtualizarSaldo(contaDestino == null ? l.Valor * -1 : l.Valor, l.PreLancamento, conta, contaDestino); //mantendo o valor pra lancamento de transferencia
                    else
                        await AtualizarCartao(l, cartao, usuarioId, true, true);

                    _repository.Delete(l);
                }

                if (!await _repository.SaveChanges())
                    throw new Exception("Não foi possível excluir no banco!");

                response.Sucesso = true;
            }
            catch (NullReferenceException ex)
            {
                _logger.LogError(ex, "Erro de NullReferenceException no método {Method} | ID: {ID} | UsuarioId: {UsuarioId}", nameof(this.DeleteParceladoAsync), id, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message;
                response.StatusCode = 404;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro no método {Method} | ID: {ID} | UsuarioId: {UsuarioId}", nameof(this.DeleteParceladoAsync), id, usuarioId);
                response.Sucesso = false;
                response.Erro = ex.Message + "\n" + ex.InnerException;
                response.StatusCode = 500;
            }

            return response;
        }

        public async Task<ResponseLancamentoDto> GetLancamentoByIdAsync(int id, int usuarioId)
        {
            return _mapper.Map<ResponseLancamentoDto>(await _repository.GetLancamentoById(id, usuarioId));
        }

        public async Task<IEnumerable<ResponseLancamentoDto>> GetLancamentosMensalAsync(int usuarioId, int mes, int ano)
        {
            return _mapper.Map<IEnumerable<ResponseLancamentoDto>>(await _repository.GetLancamentosMensal(usuarioId, mes, ano));
        }

        public async Task<decimal> GetSaldoAcumuladoAsync(DateOnly data, int usuarioId)
        {
            return await _repository.GetSaldoAcumulado(data, usuarioId);
        }

        public async Task<IEnumerable<ResponseLancamentoDto>> GetLancamentosPorCategoriaMensalAsync(int usuarioId, int categoriaId, int mes, int ano)
        {
            return _mapper.Map<IEnumerable<ResponseLancamentoDto>>(await _repository.GetLancamentosPorCategoriaMensal(usuarioId, categoriaId, mes, ano));
        }

        public async Task<IEnumerable<GastosPorCategoriaDto>> GetLancamentosGroupByCategoriaMensalAsync(int usuarioId, DateOnly data)
        {
            return await _repository.GetLancamentosGroupByCategoriaMensal(usuarioId, data);
        }

        public async Task<IEnumerable<GastosPorCategoriaDto>> GetLancamentosGroupByCategoriaAnualAsync(int usuarioId, DateOnly data)
        {
            return await _repository.GetLancamentosGroupByCategoriaAnual(usuarioId, data);
        }

        public async Task<IEnumerable<ResponseLancamentoDto>> GetLancamentosCartao(int usuarioId, DateOnly data, int cartaoId)
        {
            return _mapper.Map<IEnumerable<ResponseLancamentoDto>>(await _repository.GetLancamentosCartao(usuarioId, data.Month, data.Year, cartaoId));
        }

        #region Triggers e procedures do legado

        private async Task InsertParcelado(RequestLancamentoDto lancamentoDto, int usuarioId, Conta conta, Conta? contaDestino, Cartao? cartao) //pr_AdicionarParcelado no banco antigo
        {
            bool ultimoDiaMes = lancamentoDto.Data.Day == DateTime.DaysInMonth(lancamentoDto.Data.Year, lancamentoDto.Data.Month);
            decimal valorParcela = Math.Round(lancamentoDto.Valor / lancamentoDto.Parcelas, 2, MidpointRounding.AwayFromZero);
            decimal valorPrimeira = lancamentoDto.Valor - (valorParcela * (lancamentoDto.Parcelas - 1));
            Guid identificador = Guid.CreateVersion7();

            if (lancamentoDto.CartaoId != null) //se tiver cartao, atualiza o limite e o valor parcelado
            {
                AtualizarLimite(lancamentoDto.Valor, cartao!);
                AtualizarValorParcelado(lancamentoDto.Valor, cartao!);
            }

            for (int i = 1; i <= lancamentoDto.Parcelas; i++)
            {
                Lancamento lancamentoInsert = _mapper.Map<Lancamento>(lancamentoDto);
                lancamentoInsert.UsuarioId = usuarioId;
                lancamentoInsert.Descricao = $"{i}/{lancamentoDto.Parcelas} {lancamentoDto.Descricao}";
                lancamentoInsert.Valor = i == 1 ? valorPrimeira : valorParcela;
                lancamentoInsert.Identificador = identificador;

                DateOnly novaData = lancamentoDto.Data.AddMonths(i - 1);
                int dia = ultimoDiaMes
                    ? DateTime.DaysInMonth(novaData.Year, novaData.Month)
                    : Math.Min(lancamentoDto.Data.Day, DateTime.DaysInMonth(novaData.Year, novaData.Month)); //caso o dia do mes selecionado for maior que o ultimo dia de algum mes

                lancamentoInsert.Data = new DateOnly(novaData.Year, novaData.Month, dia);
                CalcularPreLancamento(lancamentoInsert);

                _repository.Add(lancamentoInsert);

                if (lancamentoInsert.CartaoId == null) //se o lancamento tiver cartao, atualiza o limite e o valor da fatura
                    AtualizarSaldo(lancamentoInsert.Valor, lancamentoInsert.PreLancamento, conta, contaDestino);
                else
                    await AtualizarCartao(lancamentoInsert, cartao!, usuarioId, true);
            }
        }

        private async Task InsertFixo(RequestLancamentoDto lancamentoDto, int usuarioId, Conta conta, Conta? contaDestino, Cartao? cartao) //pr_AdicionarFixo no banco antigo
        {
            bool ultimoDiaMes = lancamentoDto.Data.Day == DateTime.DaysInMonth(lancamentoDto.Data.Year, lancamentoDto.Data.Month);
            Guid identificador = Guid.CreateVersion7();

            for (int mes = lancamentoDto.Data.Month; mes <= 12; mes++)
            {
                Lancamento lancamentoInsert = _mapper.Map<Lancamento>(lancamentoDto);
                lancamentoInsert.UsuarioId = usuarioId;
                lancamentoInsert.Identificador = identificador;

                int dia = ultimoDiaMes
                    ? DateTime.DaysInMonth(lancamentoDto.Data.Year, mes)
                    : Math.Min(lancamentoDto.Data.Day, DateTime.DaysInMonth(lancamentoDto.Data.Year, mes)); //caso o dia do mes selecionado for maior que o ultimo dia de algum mes

                lancamentoInsert.Data = new DateOnly(lancamentoDto.Data.Year, mes, dia);
                CalcularPreLancamento(lancamentoInsert);

                _repository.Add(lancamentoInsert);

                if (lancamentoInsert.CartaoId == null) //se o lancamento tiver cartao, atualiza o limite e o valor da fatura
                    AtualizarSaldo(lancamentoInsert.Valor, lancamentoInsert.PreLancamento, conta, contaDestino);
                else
                    await AtualizarCartao(lancamentoInsert, cartao!, usuarioId, false);
            }
        }

        private void AtualizarSaldo(Lancamento antigo, RequestLancamentoDto novo, Conta contaOrigemAntiga, Conta contaOrigemNova, Conta? contaDestinoAntiga, Conta? contaDestinoNova) //trigger update e pr_AlterarTransf no banco antigo
        {
            decimal antigoValor = antigo.PreLancamento ? 0 : antigo.Valor;
            decimal novoValor = novo.PreLancamento ? 0 : novo.Valor;

            decimal antigoEfeitoOrigem = contaDestinoAntiga != null ? antigoValor * -1 : antigoValor;
            decimal novoEfeitoOrigem = contaDestinoNova != null ? novoValor * -1 : novoValor;

            contaOrigemAntiga.Saldo -= antigoEfeitoOrigem;
            contaOrigemNova.Saldo += novoEfeitoOrigem;
            _contaRepository.Update(contaOrigemAntiga);
            _contaRepository.Update(contaOrigemNova);

            if (contaDestinoAntiga != null)
            {
                contaDestinoAntiga.Saldo -= antigoValor;
                _contaRepository.Update(contaDestinoAntiga);
            }

            if (contaDestinoNova != null)
            {
                contaDestinoNova.Saldo += novoValor;
                _contaRepository.Update(contaDestinoNova);
            }
        }

        private void AtualizarSaldo(decimal valor, bool preLancamento, Conta conta, Conta? contaDestino = null) //pr_AlterarSaldo no banco antigo
        {
            if (preLancamento) //atualiza saldo apenas se o lancamento for de hoje ou mais antigo
                return;

            if (contaDestino != null) //colocando saldo na conta destino se o lancamento for de transferencia
            {
                conta.Saldo -= valor;
                contaDestino.Saldo += valor;
                _contaRepository.Update(contaDestino);
            }
            else
            {
                conta.Saldo += valor;
            }

            _contaRepository.Update(conta);
        }

        private void AtualizarLimite(decimal valor, Cartao cartao)
        {
            cartao.LimiteDisponivel += valor;
            _cartaoRepository.Update(cartao);
        }

        private void AtualizarValorParcelado(decimal valor, Cartao cartao)
        {
            cartao.ValorParcelado += valor * -1;
            _cartaoRepository.Update(cartao);
        }

        private async Task AtualizarCartao(Lancamento lancamento, Cartao cartao, int usuarioId, bool parcelado, bool excluir = false) //pr_InserirFatura e pr_AlterarFatura no banco antigo
        {
            decimal valorOperacao = excluir ? lancamento.Valor * -1 : lancamento.Valor;

            Categoria categoriaFatura = await _categoriaRepository.GetCategoriaPadraoFatura(usuarioId);
            DateOnly dataInicioFatura = cartao.DataFechamento.AddMonths(-1);
            DateOnly dataFinalFatura = cartao.DataFechamento.AddDays(-1);
           
            int addMonths = 0;

            if (parcelado && excluir && lancamento.Data >= dataInicioFatura)
            {
                cartao.ValorParcelado -= valorOperacao;
            }

            if (!parcelado && (lancamento.Data >= dataInicioFatura && lancamento.Data <= dataFinalFatura)) //fatura atual
            {
                AtualizarLimite(valorOperacao, cartao);
            }
            else if (lancamento.Data > dataFinalFatura) //próxima fatura
            {
                while (!(lancamento.Data >= dataInicioFatura && lancamento.Data <= dataFinalFatura))
                {
                    addMonths++;
                    dataInicioFatura = dataInicioFatura.AddMonths(1);
                    dataFinalFatura = dataFinalFatura.AddMonths(1);
                }
            }
            else if (lancamento.Data < dataInicioFatura) //fatura anterior
            {
                while (!(lancamento.Data >= dataInicioFatura && lancamento.Data <= dataFinalFatura))
                {
                    addMonths--;
                    dataInicioFatura = dataInicioFatura.AddMonths(-1);
                    dataFinalFatura = dataFinalFatura.AddMonths(-1);
                }
            }

            Lancamento fatura = await _repository.GetLancamentoFaturaCartao(cartao.Nome, cartao.DataVencimento.AddMonths(addMonths), cartao.ContaId, categoriaFatura.Id, usuarioId);

            if (fatura == null) //sem lancamento de fatura, adicionando um
            {
                if (excluir)
                    throw new Exception($"Fatura do cartão {cartao.Nome} não encontrada!");

                Lancamento lancamentoInsert = new()
                {
                    CategoriaId = categoriaFatura.Id,
                    ContaId = cartao.ContaId,
                    Tipo = "Despesa",
                    Valor = lancamento.Valor,
                    Descricao = cartao.Nome,
                    Data = cartao.DataVencimento.AddMonths(addMonths),
                    Observacao = $"Data de fechamento: {cartao.DataFechamento.AddMonths(addMonths).ToString("dd/MM/yyyy")}",
                    UsuarioId = usuarioId
                };

                CalcularPreLancamento(lancamentoInsert);

                _repository.Add(lancamentoInsert);

                //atualizando saldo direto do lancamento inserido
                AtualizarSaldo(lancamentoInsert.Valor, lancamentoInsert.PreLancamento, cartao.Conta, null);
            }
            else
            {
                fatura.Valor += valorOperacao;
                _repository.Update(fatura);

                //tirando o valor do lancamento na fatura, atualizando saldo se a fatura for pre lancamento
                AtualizarSaldo(valorOperacao, fatura.PreLancamento, cartao.Conta, null);
            }
        }

        private async Task AtualizarCartao(Lancamento antigo, RequestLancamentoDto lancamentoDto, Cartao novoCartao, Conta conta, int usuarioId)
        {
            Lancamento novo = _mapper.Map<Lancamento>(lancamentoDto);
            Cartao? antigoCartao = null;

            bool antigoTemCartao = antigo.CartaoId != null;
            bool novoTemCartao = novo.CartaoId != null;
            bool parcelado = Regex.IsMatch(antigo.Descricao, @"^[0-9]+/[0-9]+");

            if (antigoTemCartao)
                antigoCartao = await _cartaoRepository.GetCartaoById((int)antigo.CartaoId!, usuarioId) ?? throw new NullReferenceException("Cartão não encontrado!");

            if (!antigoTemCartao && novoTemCartao) //não tinha cartão, agora tem
            {
                await AtualizarCartao(novo, novoCartao, usuarioId, parcelado);
                AtualizarSaldo(antigo.Valor * -1, antigo.PreLancamento, conta); //voltando o valor para o saldo
            }
            else if (antigoTemCartao && !novoTemCartao) //tinha cartão, agora não tem
            {
                await AtualizarCartao(antigo, antigoCartao!, usuarioId, parcelado, true);
                AtualizarSaldo(novo.Valor, novo.PreLancamento, conta); //tirando o valor do saldo    
            }
            else if (antigoTemCartao && novoTemCartao) //tinha e tem cartão, mesmo sendo diferentes
            {
                await AtualizarCartao(novo, novoCartao, usuarioId, parcelado);
                await AtualizarCartao(antigo, antigoCartao!, usuarioId, parcelado, true);
            }
        }

        public async Task AlterarPreLancamentoAsync() //pr_AlterarPreLancamento no banco antigo
        {
            List<Lancamento> lancamentos = await _repository.GetLancamentosPreLancamentoOld();

            if (lancamentos.Count == 0)
                return;

            foreach (var grupo in lancamentos.GroupBy(u => u.UsuarioId))
            {
                _notification.Insert(grupo.Key, $"{grupo.Count()} {(grupo.Count() == 1 ? "lançamento foi efetivado" : "lançamentos foram efetivados")} hoje\n");

                foreach (Lancamento l in grupo)
                {
                    l.PreLancamento = false;
                    _repository.Update(l);

                    if (!l.CartaoId.HasValue)
                        AtualizarSaldo(l.Valor, false, l.Conta, l.ContaDestino);

                    _notification.Insert(grupo.Key, $"\t• {l.Descricao} - {Math.Abs(l.Valor).ToString("C2")} - {l.Tipo}\n");
                }
            }

            if (!await _repository.SaveChanges())
                throw new Exception("Não foi possível alterar no banco no banco!");
        }

        public async Task<IEnumerable<ResponseLancamentoDto>> PesquisarLancamentosAsync(PesquisaLancamentoDto pesquisaDto, int usuarioId)
        {
            return _mapper.Map<IEnumerable<ResponseLancamentoDto>>(await _repository.PesquisarLancamentos(pesquisaDto, usuarioId));
        }

        #endregion

        #region Auxiliares

        private void NormalizarLancamento(RequestLancamentoDto lancamentoDto)
        {
            CalcularPreLancamento(lancamentoDto);

            lancamentoDto.Valor = lancamentoDto.Tipo == "Despesa" ? lancamentoDto.Valor * -1 : lancamentoDto.Valor;

            lancamentoDto.Parcelas = lancamentoDto.Parcelas <= 1 ? 0 : lancamentoDto.Parcelas;

            lancamentoDto.CartaoId = lancamentoDto.CartaoId == 0 ? null : lancamentoDto.CartaoId;

            lancamentoDto.ContaDestinoId = lancamentoDto.ContaDestinoId == 0 ? null : lancamentoDto.ContaDestinoId;

            lancamentoDto.Observacao = string.IsNullOrWhiteSpace(lancamentoDto.Observacao) ? null : lancamentoDto.Observacao;
        }

        private void CalcularPreLancamento(RequestLancamentoDto lancamentoDto)
        {
            lancamentoDto.PreLancamento = lancamentoDto.Data > DateOnly.FromDateTime(DateTime.Now);
        }

        private void CalcularPreLancamento(Lancamento lancamento)
        {
            lancamento.PreLancamento = lancamento.Data > DateOnly.FromDateTime(DateTime.Now);
        }

        #endregion
    }
}