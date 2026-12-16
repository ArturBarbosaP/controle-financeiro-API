namespace MoneyAPI.Models.DTOs.Lancamento
{
    public class PesquisaLancamentoDto
    {
        private int? _id;
        public int? Id
        {
            get => _id;
            set => _id = value == null || value == 0 ? null : value;
        }

        private int? _categoriaId;
        public int? CategoriaId
        {
            get => _categoriaId;
            set => _categoriaId = value == null || value == 0 ? null : value;
        }

        private int? _contaId;
        public int? ContaId
        {
            get => _contaId;
            set => _contaId = value == null || value == 0 ? null : value;
        }

        private string? _tipo;
        public string? Tipo
        {
            get => _tipo;
            set => _tipo = string.IsNullOrWhiteSpace(value) ? null : value;
        }

        private decimal? _valor;
        public decimal? Valor
        {
            get => _valor;
            set => _valor = value == null || value == 0m ? null : value;
        }

        private string? _descricao;
        public string? Descricao
        {
            get => _descricao;
            set => _descricao = string.IsNullOrWhiteSpace(value) ? null : value;
        }

        public DateOnly? DataInicio { get; set; }

        public DateOnly? DataFim { get; set; }

        private string? _observacao;
        public string? Observacao
        {
            get => _observacao;
            set => _observacao = string.IsNullOrWhiteSpace(value) ? null : value;
        }

        public bool? Fixo { get; set; }

        public bool? PreLancamento { get; set; }

        private int? _cartaoId;
        public int? CartaoId
        {
            get => _cartaoId;
            set => _cartaoId = value == null || value == 0 ? null : value;
        }

        private int? _contaDestinoId;
        public int? ContaDestinoId
        {
            get => _contaDestinoId;
            set => _contaDestinoId = value == null || value == 0 ? null : value;
        }
    }
}