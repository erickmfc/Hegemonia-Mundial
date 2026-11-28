using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class OperacaoPacificacaoPlayModeTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static
        | BindingFlags.Public | BindingFlags.NonPublic;

    private readonly List<GameObject> objetos = new List<GameObject>();

    [UnityTest]
    public IEnumerator PresencaSemTriggerAtivaOperacaoERegistraDefesasDoMapa()
    {
        Type tipoGoverno = ResolverTipo("SistemaGovernoMundial");
        PropertyInfo instanciaGoverno = tipoGoverno.GetProperty("Instancia", Members);
        if (instanciaGoverno.GetValue(null) == null)
            CriarObjeto("Governo de teste", Vector3.zero).AddComponent(tipoGoverno);

        object governo = instanciaGoverno.GetValue(null);
        int jogador = (int)tipoGoverno.GetField("teamJogador", Members).GetValue(governo);
        const int inimigo = 62001;
        Vector3 centro = new Vector3(251000f, 450f, 251000f);
        string[] zonasObrigatorias =
        {
            "Creatys_PAC_Inicio", "Creatys_PAC_Limite", "Creatys_PAC_BloqueioSpawn",
            "Creatys_PAC_ControleFinal", "Creatys_PAC_Area_PermanenciaMilitar", "Creatys_PAC_Retirada",
            "Creatys_PAC_Chegada_01"
        };
        foreach (string zona in zonasObrigatorias)
        {
            Vector3 posicao = zona == "Creatys_PAC_Chegada_01" ? centro + Vector3.right * 300f : centro;
            CriarObjeto(zona, posicao).AddComponent(ResolverTipo("ZonaMissaoPacificacao"));
        }

        Component missao = CriarObjeto("Operação Pacificação", centro)
            .AddComponent(ResolverTipo("OperacaoPacificacaoControlador"));
        Type tipoMissao = missao.GetType();
        tipoMissao.GetField("identificadoresAreasChegada", Members)
            .SetValue(missao, new List<string> { "Creatys_PAC_Chegada_01" });
        tipoMissao.GetField("equipesInimigasDaOperacao", Members)
            .SetValue(missao, new List<int> { inimigo });

        // A unidade não tem colisor. O caminho testado é a consulta de presença.
        CriarIdentidade("Unidade do jogador", centro, jogador, "Veiculo");
        Component defesa = CriarIdentidade("Bateria existente", centro + Vector3.right * 15f, inimigo, "Estrutura");
        Component reserva = CriarIdentidade("Bateria da missão", centro + Vector3.left * 15f, inimigo + 1, "Estrutura");
        Component civil = CriarIdentidade("Prédio civil", centro + Vector3.forward * 15f, inimigo, "Estrutura");
        Component aliada = CriarIdentidade("Bateria aliada", centro + Vector3.back * 15f, jogador, "Estrutura");
        Component distante = CriarIdentidade("Bateria fora da área", centro + Vector3.back * 300f, inimigo, "Estrutura");
        reserva.gameObject.SetActive(false);

        Type tipoBateria = ResolverTipo("SistemaAntiMissil");
        FieldInfo modoPassivo = tipoBateria.GetField("modoPassivo", Members);
        Component bateriaExistente = defesa.gameObject.AddComponent(tipoBateria);
        Component bateriaReserva = reserva.gameObject.AddComponent(tipoBateria);
        Component bateriaAliada = aliada.gameObject.AddComponent(tipoBateria);
        Component bateriaDistante = distante.gameObject.AddComponent(tipoBateria);
        modoPassivo.SetValue(bateriaExistente, true);
        modoPassivo.SetValue(bateriaReserva, true);
        modoPassivo.SetValue(bateriaAliada, true);
        modoPassivo.SetValue(bateriaDistante, true);
        ((IList)tipoMissao.GetField("resistenciaInicial", Members).GetValue(missao)).Add(reserva);

        object[] inicio = { null };
        Assert.That(tipoMissao.GetMethod("TentarIniciar", Members).Invoke(missao, inicio), Is.True, inicio[0] as string);
        Assert.That(tipoMissao.GetProperty("Estado", Members).GetValue(missao).ToString(), Is.EqualTo("AguardandoChegada"));

        tipoMissao.GetMethod("AoTickSimulacao", Members).Invoke(missao, new object[] { 1, 1f });
        Assert.That(tipoMissao.GetProperty("Estado", Members).GetValue(missao).ToString(), Is.EqualTo("OperacaoAtiva"));
        Assert.That(tipoMissao.GetProperty("ResistenciaInimigaRestante", Members).GetValue(missao), Is.EqualTo(2));
        Assert.That(reserva.gameObject.activeInHierarchy, Is.True);
        Assert.That(modoPassivo.GetValue(bateriaExistente), Is.False);
        Assert.That(modoPassivo.GetValue(bateriaReserva), Is.False);
        Assert.That(modoPassivo.GetValue(bateriaAliada), Is.True);
        Assert.That(modoPassivo.GetValue(bateriaDistante), Is.True);
        Assert.That(tipoMissao.GetMethod("RegistrarUnidadeInimiga", Members).Invoke(missao, new[] { civil }), Is.False);
        yield return null;
    }

    [UnityTest]
    public IEnumerator RadarVoltaAVarrerAoReativarBateria()
    {
        GameObject objeto = CriarObjeto("Bateria reativável", Vector3.zero);
        MonoBehaviour bateria = (MonoBehaviour)objeto.AddComponent(ResolverTipo("SistemaAntiMissil"));
        const string varredura = "ProcurarAmeacaMisseis";
        yield return null;

        Assert.That(bateria.IsInvoking(varredura), Is.True);
        objeto.SetActive(false);
        Assert.That(bateria.IsInvoking(varredura), Is.False);
        objeto.SetActive(true);
        Assert.That(bateria.IsInvoking(varredura), Is.True);
    }

    [UnityTearDown]
    public IEnumerator LimparObjetos()
    {
        for (int i = objetos.Count - 1; i >= 0; i--)
            Object.Destroy(objetos[i]);
        objetos.Clear();
        yield return null;
    }

    private GameObject CriarObjeto(string nome, Vector3 posicao)
    {
        GameObject objeto = new GameObject(nome);
        objeto.transform.position = posicao;
        objetos.Add(objeto);
        return objeto;
    }

    private Component CriarIdentidade(string nome, Vector3 posicao, int team, string tipo)
    {
        Component identidade = CriarObjeto(nome, posicao).AddComponent(ResolverTipo("IdentidadeUnidade"));
        identidade.GetType().GetField("teamID", Members).SetValue(identidade, team);
        identidade.GetType().GetField("tipoUnidade", Members)
            .SetValue(identidade, Enum.Parse(ResolverTipo("TipoUnidade"), tipo));
        return identidade;
    }

    private static Type ResolverTipo(string nome)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type tipo = assembly.GetType(nome);
            if (tipo != null) return tipo;
        }
        throw new InvalidOperationException("Tipo de gameplay não encontrado: " + nome);
    }
}
