using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Telerik.Windows.Controls;
using Telerik.Windows.Controls.GridView;

namespace Apontamento.Views.Producao;

public partial class EscalaSemanal : UserControl
{
    private readonly string area;
    private List<PeriodoEscala> periodos = [];
    private List<SemanaPessoa> pessoas = [];
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private PeriodoEscala Semana => (PeriodoEscala)Periodo.SelectedItem;

    public EscalaSemanal(string area)
    {
        this.area = area;
        InitializeComponent();
        Filtro.ItemsSource = new[] { "Todos", "Não apontado", "Parcial", "Apontado", "Excedente", "Sem escala", "Folga", "Feriado", "Férias", "Afastamento", "Previsto" };
        Filtro.SelectedIndex = 0;
    }

    private async void Iniciar(object sender, RoutedEventArgs e)
    {
        Loaded -= Iniciar;
        await Executar(async () =>
        {
            periodos = await EscalaDados.Calendario();
            if (periodos.Count == 0) throw new InvalidOperationException("Calendário ht.t_semana vazio.");
            Periodo.ItemsSource = periodos;
            Periodo.SelectedItem = periodos.LastOrDefault(p => p.Inicio <= DateTime.Today) ?? periodos[0];
            await Carregar();
        });
    }

    private async Task Executar(Func<Task> tarefa)
    {
        if (!Painel.IsEnabled) return;
        Painel.IsEnabled = false;
        try { await tarefa(); }
        catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "Escala semanal"); }
        finally { Painel.IsEnabled = true; }
    }

    private void Anterior(object sender, RoutedEventArgs e) { if (Periodo.SelectedIndex > 0) Periodo.SelectedIndex--; }
    private void Proxima(object sender, RoutedEventArgs e) { if (Periodo.SelectedIndex+1 < periodos.Count) Periodo.SelectedIndex++; }
    private async void MudouSemana(object sender, SelectionChangedEventArgs e)
    {
        if (Periodo.SelectedItem != null && Painel.IsEnabled) await Executar(Carregar);
    }
    private async void Atualizar(object sender, RoutedEventArgs e)
    {
        if (Periodo.SelectedItem == null) Iniciar(sender,e);
        else await Executar(Carregar);
    }

    private async Task Carregar()
    {
        pessoas = [];
        Grid.ItemsSource = null;
        Detalhes.ItemsSource = null;
        Resumo.Text = "";
        var quantidade = (Semana.Fim - Semana.Inicio).Days + 1;
        if (quantidade > 7) throw new InvalidOperationException("Semana com mais de sete dias em ht.t_semana.");
        for (int i=0; i<7; i++)
        {
            Grid.Columns["Dia"+i].IsVisible = i < quantidade;
            Grid.Columns["Dia"+i].Header = Semana.Inicio.AddDays(i).ToString("ddd dd/MM",Br);
        }
        pessoas = await EscalaDados.Ler(area,Semana);
        Mostrar();
    }

    private bool Visivel(DiaEscala d) => Filtro.SelectedIndex <= 0 || d.Situacao == (string)Filtro.SelectedItem;
    private void Filtrar(object sender, SelectionChangedEventArgs e) => Mostrar();
    private void Mostrar()
    {
        var lista = pessoas.Where(f => f.Dias.Any(Visivel)).ToList();
        Grid.ItemsSource = lista;
        Grid.SelectedItem = lista.FirstOrDefault();
        Resumo.Text = $"{area} · {lista.Count} funcionários · Horas apontadas / previstas (decimais) · Pendência até hoje: {lista.SelectMany(f => f.Dias).Where(d => Visivel(d) && d.Data <= DateTime.Today).Sum(d => d.Falta ?? 0):N2} h";
    }
    private void Detalhar(object sender, SelectionChangeEventArgs e) =>
        Detalhes.ItemsSource = (Grid.SelectedItem as SemanaPessoa)?.Dias;

    private async void DuploClique(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is DiaEscala or SemanaPessoa)
            await Executar(() => Aplicar("Editar"));
    }
    private async void Acao(object sender, RoutedEventArgs e) =>
        await Executar(() => Aplicar((string)((FrameworkElement)sender).Tag));

    private async Task Aplicar(string acao)
    {
        var selecionados = Grid.SelectedItems.OfType<SemanaPessoa>().Select(f =>
            new SemanaPessoa(f.Dias.Select(d => d.Copia()).ToArray())).ToList();
        if (selecionados.Count == 0) throw new InvalidOperationException("Selecione os funcionários.");
        if (selecionados.Any(f => f.Dias.Any(d => d.Fechada != (acao=="Reabrir"))))
            throw new InvalidOperationException("Selecione apenas escalas " + (acao=="Reabrir" ? "fechadas." : "abertas."));
        if (acao=="Editar" && !Editar(selecionados)) return;
        if (acao=="Copiar")
        {
            if (Periodo.SelectedIndex < 1) throw new InvalidOperationException("Não há semana anterior.");
            var anterior = await EscalaDados.Ler(area,periodos[Periodo.SelectedIndex-1]);
            var mapa = anterior.SelectMany(f => f.Dias).ToDictionary(d => (d.Codigo,d.Data));
            foreach (var d in selecionados.SelectMany(f => f.Dias))
            {
                if (!mapa.TryGetValue((d.Codigo,d.Data.AddDays(-7)),out var de) || de.Revisao==0)
                    throw new InvalidOperationException($"{d.Nome}: não há escala gravada na semana anterior para {d.Dia}.");
                d.Normais=de.Normais;
                d.Entrada=de.Entrada;
                d.SaidaAlmoco=de.SaidaAlmoco;
                d.EntradaAlmoco=de.EntradaAlmoco;
                d.Saida=de.Saida;
                d.Extras=de.Extras;
                d.Tipo=de.Tipo;
            }
        }
        foreach (var f in selecionados)
        {
            foreach (var d in f.Dias)
            {
                if (acao=="Padrão") d.UsarPadrao();
                d.Fechada=acao=="Fechar";
            }
            f.Validar();
        }
        var aviso = acao=="Fechar" ? $"\nPendência até hoje: {selecionados.Sum(f=>f.Falta):N2} h. Apenas quem fechou poderá reabrir." : "";
        if (MessageBox.Show(Window.GetWindow(this), $"{Semana}\n{acao}: gravar a escala de {selecionados.Count} funcionário(s)?{aviso}",
            "Confirmar escala",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        await EscalaDados.Salvar(area,selecionados,acao=="Reabrir");
        await Carregar();
    }

    private bool Editar(List<SemanaPessoa> lista)
    {
        var painel = new StackPanel { Margin = new Thickness(14) };
        var janela = new Window { Owner=Window.GetWindow(this), WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Title=lista.Count==1 ? lista[0].Nome : $"{lista.Count} funcionários", SizeToContent=SizeToContent.WidthAndHeight,
            MaxWidth=SystemParameters.WorkArea.Width, MaxHeight=SystemParameters.WorkArea.Height,
            Content=new ScrollViewer { Content=painel, HorizontalScrollBarVisibility=ScrollBarVisibility.Auto, VerticalScrollBarVisibility=ScrollBarVisibility.Auto }, Language=Language };
        painel.Children.Add(new TextBlock { Text=$"{Semana}  ·  Horas decimais", FontWeight=FontWeights.Bold });
        var campos = new List<(CheckBox Aplicar, Action<SemanaPessoa> Gravar)>();
        var turnos = new List<TurnoDia>();
        bool perguntando = false;
        TurnoDia? repeticao = null;
        static string Assinatura(TurnoDia t) => $"{t.Entrada:O}|{t.SaidaAlmoco:O}|{t.EntradaAlmoco:O}|{t.Saida:O}";
        var conferidos = new Dictionary<TurnoDia,string>();
        void ConferirSaida(RadTimePicker hora, TurnoDia origem)
        {
            if (perguntando || !janela.IsVisible) return;
            perguntando = true;
            janela.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (!janela.IsVisible || hora.IsKeyboardFocusWithin || origem.Folga ||
                        origem.Horas == null || conferidos[origem] == Assinatura(origem)) return;
                    conferidos[origem] = Assinatura(origem);
                    if (MessageBox.Show(janela,
                        $"Aplicar os horários de {origem.Dia} aos demais dias de trabalho?\nAs folgas e as horas extras de cada funcionário serão preservadas.",
                        "Repetir horários", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    repeticao = new TurnoDia(origem.Dia);
                    repeticao.CopiarHorarios(origem);
                    foreach (var destino in turnos.Where(t => t.Trabalha && t != origem))
                    {
                        destino.CopiarHorarios(origem);
                        conferidos[destino] = Assinatura(destino);
                    }
                }
                finally { perguntando = false; }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }
        var cab = new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(0,12,0,4) };
        foreach (var (texto,largura) in new[] { ("Aplicar",65),("Data",120),("Tipo",155),("Entrada",110),("Saída almoço",110),("Retorno",110),("Saída",110),("Normais",95),("Extras",95) })
            cab.Children.Add(new TextBlock { Text=texto, Width=largura });
        painel.Children.Add(cab);
        static decimal Valor(TextBox campo)
        {
            if (decimal.TryParse(campo.Text.Trim().Replace('.',','),NumberStyles.AllowDecimalPoint,Br,out var n)) return n;
            throw new InvalidOperationException("Informe as horas em decimal, por exemplo 8,50.");
        }
        foreach (var d in lista[0].Dias)
        {
            var linha = new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(0,3,0,3) };
            painel.Children.Add(linha);
            var aplicar = new CheckBox { IsChecked=lista.Count==1 && !(d.Revisao>0 && d.Tipo=="Trabalho" && d.Entrada==null), Width=65, VerticalAlignment=VerticalAlignment.Center };
            linha.Children.Add(aplicar);
            linha.Children.Add(new TextBlock { Text=d.Data.ToString("ddd dd/MM",Br), Width=120, VerticalAlignment=VerticalAlignment.Center });
            var tipo = new RadComboBox { Width=151, Margin=new Thickness(2), ItemsSource=new[]{"Trabalho","Folga","Feriado","Férias","Afastamento"},SelectedItem=d.Tipo };
            linha.Children.Add(tipo);
            var turno = d.Turno();
            turnos.Add(turno);
            conferidos[turno] = Assinatura(turno);
            foreach (var campo in new[] { nameof(TurnoDia.Entrada),nameof(TurnoDia.SaidaAlmoco),nameof(TurnoDia.EntradaAlmoco),nameof(TurnoDia.Saida) })
            {
                var hora = new RadTimePicker { Width=106, Margin=new Thickness(2), DataContext=turno };
                hora.SetBinding(RadTimePicker.SelectedValueProperty, new Binding(campo) { Mode=BindingMode.TwoWay, UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged });
                hora.SetBinding(IsEnabledProperty, new Binding(nameof(TurnoDia.Trabalha)));
                if (campo == nameof(TurnoDia.Saida))
                    hora.LostKeyboardFocus += (_,_) => ConferirSaida(hora, turno);
                linha.Children.Add(hora);
            }
            var normais = new TextBlock { Width=91, Margin=new Thickness(2), VerticalAlignment=VerticalAlignment.Center, Text=d.Normais?.ToString("F2",Br) ?? "-" };
            var extras = new TextBox { Width=91, Margin=new Thickness(2), Padding=new Thickness(4), Text=d.Extras.ToString("F2",Br) };
            linha.Children.Add(normais);
            linha.Children.Add(extras);
            bool tipoEditado = false, extrasEditadas = false;
            tipo.SelectionChanged += (_,_) =>
            {
                tipoEditado = true;
                turno.Folga=(string)tipo.SelectedItem!="Trabalho";
            };
            turno.PropertyChanged += (_,_) =>
            {
                aplicar.IsChecked=true;
                normais.Text=DiaEscala.HorasDecimais(turno)?.ToString("F2",Br) ?? "-";
            };
            extras.TextChanged += (_,_) => { extrasEditadas=true; aplicar.IsChecked=true; };
            campos.Add((aplicar, f =>
            {
                var dia=f.Dias.Single(x=>x.Data==d.Data);
                if (repeticao != null && !tipoEditado && dia.Tipo != "Trabalho") return;
                dia.AplicarTurno(turno,(string)tipo.SelectedItem);
                if (repeticao == null || extrasEditadas) dia.Extras=Valor(extras);
            }));
        }
        if (lista.Count>1) painel.Children.Add(new TextBlock { Text=$"Base: {lista[0].Nome}. Só os dias marcados serão copiados.", MaxWidth=530, TextWrapping=TextWrapping.Wrap });
        var ok = new RadButton { Content="Conferir e salvar", Padding=new Thickness(12,6,12,6), HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(0,12,0,0) };
        painel.Children.Add(ok);
        ok.Click += (_,_) =>
        {
            if (perguntando) return;
            try
            {
                var marcados = campos.Where(c=>c.Aplicar.IsChecked==true).ToList();
                if (marcados.Count==0)
                    throw new InvalidOperationException("Marque os dias a aplicar.");
                var copia=lista.Select(f=>new SemanaPessoa(f.Dias.Select(d=>d.Copia()).ToArray())).ToList();
                foreach (var f in copia)
                {
                    // Um dia de folga na escala exibida pode ser trabalhado por outro selecionado.
                    if (repeticao != null)
                        foreach (var dia in f.Dias.Where(d => d.Tipo=="Trabalho" && turnos.Any(t => t.Dia==d.Dia && t.Folga)))
                            dia.AplicarTurno(repeticao,"Trabalho");
                    foreach (var campo in marcados) campo.Gravar(f);
                    f.Validar();
                }
                lista.Clear();
                lista.AddRange(copia);
                janela.DialogResult=true;
            }
            catch (Exception ex) { MessageBox.Show(janela,ex.Message,"Escala"); }
        };
        return janela.ShowDialog()==true;
    }

    private void Excel(object sender, RoutedEventArgs e)
    {
        try
        {
            var tabela = new DataTable();
            foreach (var titulo in new[]{"Área","Semana","Código","Funcionário","Setor","Subsetor","Data","Tipo","Entrada","Saída almoço","Retorno","Saída","Normais","Extras","Previstas","Apontadas","Falta","Excesso","Situação","Escala"})
                tabela.Columns.Add(titulo,typeof(object));
            foreach (var f in Grid.Items.OfType<SemanaPessoa>())
                foreach (var d in f.Dias.Where(Visivel))
                    tabela.Rows.Add(area,Semana.Semana,d.Codigo,d.Nome,d.Setor,d.Subsetor,d.Data,d.Tipo,d.Entrada,d.SaidaAlmoco,d.EntradaAlmoco,d.Saida,d.Normais,d.Extras,
                        d.Previstas,d.Apontadas,d.Data<=DateTime.Today ? d.Falta : null,d.Excesso,d.Situacao,f.Estado);
            if (tabela.Rows.Count>0) ((MainWindow)Application.Current.MainWindow).ExportDataTableToExcelAndOpen(tabela,$"ESCALA_{area}_{Semana.Inicio:yyyyMMdd}.xlsx");
        }
        catch (Exception ex) { MessageBox.Show(ex.Message,"Excel"); }
    }
}
