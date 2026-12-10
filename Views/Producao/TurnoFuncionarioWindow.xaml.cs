using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using Apontamento.DataBase.Model;

namespace Apontamento.Views.Producao;

public partial class TurnoFuncionarioWindow : Window
{
    private readonly int[] ids;
    private readonly TurnoDia[] dias = TurnoDia.Dias.Select(d => new TurnoDia(d)).ToArray();
    private readonly TurnoFuncionarioRepository repository = new();
    private string? snapshot;
    private bool ocupado;
    private bool perguntandoCopia;
    private readonly Dictionary<string, string> turnosConferidos = new();
    private static string Assinatura(TurnoDia d) => $"{d.Entrada:O}|{d.SaidaAlmoco:O}|{d.EntradaAlmoco:O}|{d.Saida:O}|{d.Folga}";
    public TurnoFuncionarioWindow(IReadOnlyCollection<FuncionarioModel> selecionados)
    {
        InitializeComponent();
        ids = selecionados.Select(f => checked((int)(f.codfun ?? throw new InvalidOperationException("Funcionario sem codigo.")))).Distinct().OrderBy(i => i).ToArray();
        funcionarios.Text = $"{ids.Length} funcionario(s):\n" + string.Join("; ", selecionados.Select(f => $"{f.codfun} - {f.nome_apelido}"));
        diasGrid.ItemsSource = dias;
        foreach (var dia in dias)
            dia.PodeMarcarFolga = () =>
            {
                if (ocupado || dias.Count(d => d.Folga) < 2) return true;
                status.Text = "A escala permite exatamente duas folgas por semana. Desmarque outra folga antes de trocar o dia.";
                return false;
            };
    }
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        ocupado = true; conteudo.IsEnabled = false;
        try
        {
            var result = await repository.Carregar(ids);
            snapshot = result.Snapshot;
            foreach (var r in result.Registros)
            {
                var d = dias.FirstOrDefault(d => d.Dia == r.dia.Trim().ToUpperInvariant());
                if (d == null) continue;
                d.Entrada = TurnoFuncionarioRepository.Horario(r.entrada);
                d.SaidaAlmoco = TurnoFuncionarioRepository.Horario(r.saida_almoco);
                d.EntradaAlmoco = TurnoFuncionarioRepository.Horario(r.entrada_almoco);
                d.Saida = TurnoFuncionarioRepository.Horario(r.saida);
                d.Folga = r.folga == true;
            }
        }
        catch (Exception ex) { status.Text = ex.Message; }
        finally { ocupado = false; conteudo.IsEnabled = true; }
    }
    private async void OnSalvar(object sender, RoutedEventArgs e)
    {
        if (ocupado || perguntandoCopia || !diasGrid.CommitEdit()) return;
        try
        {
            if (snapshot == null) throw new InvalidOperationException("Reabra a janela para carregar os turnos antes de salvar.");
            var selecionados = dias.Where(d => d.Aplicar).ToArray();
            if (selecionados.Length == 0) throw new InvalidOperationException("Marque ao menos um dia na coluna Aplicar.");
            foreach (var dia in selecionados) dia.Calcular();
            if (dias.Count(d => d.Folga) != 2)
                throw new InvalidOperationException("Marque exatamente duas folgas na semana antes de salvar.");
            var total = dias.Sum(d => d.Calcular());
            if (total > 42 + 1e-9)
                throw new InvalidOperationException($"Total semanal de {total:N2} horas. O limite e 42 horas.");
            if (MessageBox.Show(this, $"Aplicar o turno de {string.Join(", ", selecionados.Select(d => d.Dia))} a {ids.Length} funcionario(s)? Os turnos existentes desses dias serao substituidos.",
                "Confirmar turno", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            ocupado = true; conteudo.IsEnabled = false;
            await repository.Salvar(ids, selecionados, snapshot);
            ocupado = false;
            DialogResult = true;
        }
        catch (Exception ex) { status.Text = ex.Message; }
        finally { ocupado = false; conteudo.IsEnabled = true; }
    }
    private void OnSaidaConcluida(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        if (ocupado || perguntandoCopia || snapshot == null || sender is not FrameworkElement campo) return;
        perguntandoCopia = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                if (!IsVisible || campo.IsKeyboardFocusWithin || campo.DataContext is not TurnoDia origem || origem.Folga) return;
                try { origem.Calcular(); }
                catch (InvalidOperationException ex) { status.Text = ex.Message; return; }
                var assinatura = Assinatura(origem);
                if (turnosConferidos.TryGetValue(origem.Dia, out var anterior) && anterior == assinatura) return;
                turnosConferidos[origem.Dia] = assinatura;
                origem.Aplicar = true;
                var resposta = MessageBox.Show(this,
                    $"Deseja aplicar os horarios de {origem.Dia} aos demais dias de trabalho?\n\n" +
                    "Os dias marcados como folga serao preservados. Apenas os horarios dos demais dias serao substituidos.",
                    "Repetir turno", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (resposta == MessageBoxResult.Yes)
                {
                    foreach (var destino in dias.Where(d => !d.Folga && !ReferenceEquals(d, origem)))
                    {
                        destino.Entrada = origem.Entrada;
                        destino.SaidaAlmoco = origem.SaidaAlmoco;
                        destino.EntradaAlmoco = origem.EntradaAlmoco;
                        destino.Saida = origem.Saida;
                        destino.Aplicar = true;
                        turnosConferidos[destino.Dia] = Assinatura(destino);
                    }
                    status.Text = "Horarios copiados. Confira a semana e as duas folgas antes de salvar.";
                }
                diasGrid.Items.Refresh();
            }
            finally { perguntandoCopia = false; }
        }), System.Windows.Threading.DispatcherPriority.Background);
    }
    private void OnCancelar(object sender, RoutedEventArgs e) { if (!ocupado) DialogResult = false; }
    private void OnClosing(object? sender, CancelEventArgs e) { if (ocupado) e.Cancel = true; }
}

