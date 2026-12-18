using Apontamento.Views.Producao;

var dias = Enumerable.Range(0,7).Select(i => new DiaEscala
{
    Data=DateTime.Today.AddDays(i-7), FolgaPadrao=i<2, EntradaPadrao="08:00",
    SaidaAlmocoPadrao="12:00", EntradaAlmocoPadrao="13:00", SaidaPadrao="17:24"
}).ToArray();
foreach (var d in dias) d.UsarPadrao();
var teste = new DiaEscala { EntradaPadrao="08:00", SaidaPadrao="16:30" };
teste.UsarPadrao();
if (teste.Normais!=8.50m) throw new Exception("Jornada contínua");
teste.SaidaAlmocoPadrao="12:00";
teste.UsarPadrao();
if (teste.Normais!=null) throw new Exception("Intervalo incompleto");
teste.EntradaAlmocoPadrao="13:15";
teste.UsarPadrao();
if (teste.Normais!=7.25m) throw new Exception("Intervalo de 75 minutos");
var turno=teste.Turno();
turno.Saida=DateTime.Today.AddHours(17);
teste.AplicarTurno(turno,"Trabalho");
var destino = new TurnoDia("SEXTA-FEIRA");
destino.CopiarHorarios(turno);
if (destino.Horas != 7.75) throw new Exception("Cópia dos períodos");
destino.Folga = true;
destino.CopiarHorarios(turno);
if (!destino.Folga || destino.Entrada != null || destino.Saida != null || destino.Horas != 0)
    throw new Exception("Folga alterada pela cópia");
if (teste.Normais!=7.75m || teste.SaidaPadrao!="16:30") throw new Exception("Alteração semanal");
var semana = new SemanaPessoa(dias);
dias[2].Extras=1.50m;
dias[2].Apontadas=8.40m;
dias[3].Apontadas=9.90m;
dias[4].Apontadas=8.40m;
semana.Validar();
var hoje=DateTime.Today;
var faltas=dias.Where(d=>d.PendenteEm(hoje)).ToArray();
if (faltas.Length!=3 || faltas[0].Falta!=1.50m || faltas[1].Falta!=8.40m ||
    faltas[2].Falta!=8.40m || faltas.Sum(d=>d.Falta)!=18.30m)
    throw new Exception("Pendências parciais e totais");
var falta=dias[5].Copia();
falta.Admissao=falta.Data.AddDays(1);
if (falta.PendenteEm(hoje)) throw new Exception("Antes da admissão");
falta.Admissao=null;
falta.Demissao=falta.Data.AddDays(-1);
if (falta.PendenteEm(hoje)) throw new Exception("Após a demissão");
falta.Demissao=null;
if (falta.PendenteEm(falta.Data.AddDays(-1)) || new DiaEscala().PendenteEm(hoje))
    throw new Exception("Data futura ou sem escala");
if (semana.Normais!=42 || semana.Extras!=1.50m || dias[2].Situacao!="Parcial" ||
    dias[3].Situacao!="Excedente" || dias[4].Situacao!="Apontado" ||
    dias[5].Situacao!="Não apontado" || semana.Falta!=18.30m || dias[0].Situacao!="Folga")
    throw new Exception("Conferência diária incorreta");
if (new DiaEscala().Situacao!="Sem escala" ||
    new DiaEscala { Data=DateTime.Today.AddDays(1),Normais=8 }.Situacao!="Previsto")
    throw new Exception("Falsa pendência");
void Recusar()
{
    try { semana.Validar(); }
    catch (InvalidOperationException) { return; }
    throw new Exception("Semana inválida aceita");
}
dias[4].Normais=8.41m;
Recusar();
dias[4].Normais=0;
dias[4].Tipo="Folga";
Recusar();
dias[4].Tipo="Feriado";
dias[0].Tipo="Trabalho";
dias[0].Normais=5;
Recusar();
Console.WriteLine("OK: decimais, extras, pendências, excedentes, folgas, limite e datas futuras.");
