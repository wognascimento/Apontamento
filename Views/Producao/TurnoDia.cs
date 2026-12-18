using System;
using System.ComponentModel;

namespace Apontamento.Views.Producao;

public sealed class TurnoDia : INotifyPropertyChanged
{
    public static readonly string[] Dias = { "DOMINGO", "SEGUNDA-FEIRA", "TERÇA-FEIRA", "QUARTA-FEIRA", "QUINTA-FEIRA", "SEXTA-FEIRA", "SÁBADO" };
    public string Dia { get; }
    public bool Aplicar { get; set; }
    public Func<bool>? PodeMarcarFolga { get; set; }
    private bool folga;
    private DateTime? entrada, saidaAlmoco, entradaAlmoco, saida;
    public bool Folga
    {
        get => folga;
        set
        {
            if (value && !folga && PodeMarcarFolga?.Invoke() == false)
            {
                Atualizar();
                return;
            }
            folga = value;
            if (value) entrada = saidaAlmoco = entradaAlmoco = saida = null;
            Atualizar();
        }
    }
    public bool Trabalha => !Folga;
    public DateTime? Entrada { get => entrada; set { entrada = value; Atualizar(); } }
    public DateTime? SaidaAlmoco { get => saidaAlmoco; set { saidaAlmoco = value; Atualizar(); } }
    public DateTime? EntradaAlmoco { get => entradaAlmoco; set { entradaAlmoco = value; Atualizar(); } }
    public DateTime? Saida { get => saida; set { saida = value; Atualizar(); } }
    public double? Horas { get { try { return Calcular(); } catch (InvalidOperationException) { return null; } } }
    public TurnoDia(string dia) { Dia = dia; }
    public void CopiarHorarios(TurnoDia origem)
    {
        if (Folga || origem.Folga || ReferenceEquals(this, origem)) return;
        Entrada = origem.Entrada;
        SaidaAlmoco = origem.SaidaAlmoco;
        EntradaAlmoco = origem.EntradaAlmoco;
        Saida = origem.Saida;
    }
    public double Calcular()
    {
        if (Folga) return 0;
        if (Entrada == null || Saida == null) throw new InvalidOperationException($"{Dia}: informe entrada e saida ou marque Folga.");
        var inicio = Entrada.Value.TimeOfDay;
        var fim = Saida.Value.TimeOfDay;
        if (fim <= inicio) throw new InvalidOperationException($"{Dia}: a saida deve ser posterior a entrada, no mesmo dia.");
        if (SaidaAlmoco.HasValue != EntradaAlmoco.HasValue)
            throw new InvalidOperationException($"{Dia}: preencha os dois horarios do almoco.");
        var horas = fim - inicio;
        if (SaidaAlmoco.HasValue)
        {
            var intervaloInicio = SaidaAlmoco.Value.TimeOfDay;
            var intervaloFim = EntradaAlmoco!.Value.TimeOfDay;
            if (intervaloInicio < inicio || intervaloFim <= intervaloInicio || intervaloFim > fim)
                throw new InvalidOperationException($"{Dia}: os horarios de almoco devem estar em ordem e dentro do turno.");
            horas -= intervaloFim - intervaloInicio;
        }
        if (horas <= TimeSpan.Zero) throw new InvalidOperationException($"{Dia}: o turno deve ter horas trabalhadas.");
        return horas.TotalHours;
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Atualizar() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}

