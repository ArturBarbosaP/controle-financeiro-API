namespace MoneyAPI.Models.DTOs.Lancamento
{
    public class PesquisaLancamentoDto
    {
        public int? Id { get; set; }

        public int? CategoriaId { get; set; }

        public int? ContaId { get; set; }

        public string? Tipo { get; set; }

        public decimal? Valor {  get; set; }

        public string? Descricao { get; set; }

        public DateOnly? DataInicio { get; set; }

        public DateOnly? DataFim { get; set; }

        public string? Observacao { get; set; }

        public bool? Fixo { get; set; }

        public bool? PreLancamento { get; set; }

        public int? CartaoId { get; set; }

        public int? ContaDestinoId { get; set; }
    }
}