using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum DominioControleUnidade
{
    Terrestre,
    NavalSuperficie,
    NavalSubmerso,
    Aereo
}

public enum OrdemControleUnidade
{
    Ociosa,
    Movendo,
    Parada,
    Recuando,
    Patrulhando,
    Seguindo
}

[System.Serializable]
public struct EstadoControleUnidadeSnapshot
{
    public DominioControleUnidade dominio;
    public OrdemControleUnidade ordemAtual;
    public bool modoCombateAtivo;
    public string executorAtivo;
    public bool bloqueada;
    public string motivoBloqueio;
    public bool possuiDestinoOrdenado;
    public Vector3 ultimoDestino;
}

public class ControleUnidade : MonoBehaviour
{
    // O controlador central encaminha ordens navais para a mesma rota de água
    // usada pela física realista e pelas patrulhas.
    private static readonly int VelocidadeAnimatorHash = Animator.StringToHash("Velocidade");

    private NavMeshAgent agente;
    private NavMeshPath caminhoAutonomiaNavMesh;
    private Animator animator; // Referência para as animações
    private bool animatorPossuiVelocidade;
    
    public GameObject anelSelecao; 
    public bool selecionado = false;

    private string ultimoMotivoRecusaOrdem = string.Empty;
    public string UltimoMotivoRecusaOrdem => ultimoMotivoRecusaOrdem;

    private void DefinirMotivoRecusaOrdem(string motivo)
    {
        ultimoMotivoRecusaOrdem = string.IsNullOrWhiteSpace(motivo)
            ? "o controlador recusou a ordem sem informar o motivo"
            : motivo;
    }

    [Header("Imigração / Fronteira")]
    public bool aguardandoVisto = false;
    public bool vistoAprovado = false;
    private int ultimoDonoChao = -1;

    // --- CONTROLE AÉREO ---
    private VooHelicoptero scriptVoo;
    private bool ehAereo = false;
    private Vector3 destinoAereo;
    private bool voando = false;
    public float velocidadeVoo = 8.0f; // Velocidade base para helicópteros
    private float multiplicadorVelocidadeComandoHud = 1f;
    public float MultiplicadorVelocidadeComandoHud => multiplicadorVelocidadeComandoHud;

    // --- DETECÇÃO DE CONFLITO ---
    private Helicoptero helicopteroExterno;
    private ControleAviao controleAviao;
    private ControleAviaoCaca controleAviaoCaca;
    private LancadorMisselCaca lancadorMisselCaca;
    private AviaoBombardeiro aviaoBombardeiro;
    private C700TransporteAereo c700TransporteAereo;
    private HovercraftTransporte hovercraftTransporte;
    private ControleNavioRealista controleNavioRealista;
    private NavegacaoInteligenteNaval navegacaoInteligenteNaval;
    private ControleSubmarino controleSubmarino;
    private MovimentoRealTerrestre movimentoRealTerrestre;
    private NavioPetroleiro navioPetroleiro;
    private Hegemonia.Aeronaves.C17.C17TransporteController c17Transporte;
    private IdentidadeIA identidadeIA;
    private IdentidadeUnidade identidadeUnidade;

    // --- SISTEMA DE VELOCIDADE DINÂMICA (Para Seguir) ---
    private float velocidadeOriginalSalva = -1f;
    private bool limiteVelocidadeAtivo = false;
    private float velocidadeAlvoLimiteSalva = -1f;
    [SerializeField] private Vector3 pontoRetornoInicial;
    [SerializeField] private bool possuiPontoRetornoInicial;
    private Vector3 ultimoDestinoOrdenado = Vector3.zero;
    private bool possuiDestinoOrdenado = false;
    private readonly EstadoOtimizacaoTatica estadoOtimizacao = new EstadoOtimizacaoTatica();
    private Vector3 posicaoWatchdogAnterior;
    private float tempoSemProgressoOrdem;
    private float proximoWatchdogOrdem;
    private float proximoRelatorioWatchdogBloqueado;
    private int reemissoesWatchdogOrdem;
    private float proximoRefreshVisualCaminho;
    private float proximoReplanNavMesh;
    private float proximaRecuperacaoMovimento;
    private float proximaVerificacaoTerritorio;
    private Vector3 ultimoDestinoReplanNavMesh;
    private ControleOrdemMovimentoRuntime controleOrdemMovimento;
    private int sequenciaOrdemMovimento;
    private string assinaturaPatrulhaAtual = string.Empty;
    private const float IntervaloWatchdogOrdem = 1.25f;
    private const float TempoMaximoSemProgresso = 7.5f;
    private const float IntervaloRelatorioWatchdogBloqueado = 8f;
    private const float RaioAjusteDestinoTerrestre = 850f;
    private const float DistanciaMaximaAjusteCostaTerrestre = 20000f;
    private const float PassoBuscaCostaTerrestre = 250f;
    private const float MargemInteriorCostaTerrestre = 12f;
    private const float RaioBuscaNavMeshCostaTerrestre = 20f;
    private const int IteracoesRefinamentoCostaTerrestre = 12;
    private const int MaxReemissoesWatchdogOrdem = 2;
    private bool cacheCombateSujo = true;
    private ControleTorreta[] cacheTorretas = System.Array.Empty<ControleTorreta>();
    private ControleTorretaModular[] cacheTorretasModulares = System.Array.Empty<ControleTorretaModular>();
    private SistemaDeTiro[] cacheSistemasDeTiro = System.Array.Empty<SistemaDeTiro>();
    private ControleNavioRealista[] cacheNaviosRealistas = System.Array.Empty<ControleNavioRealista>();
    private SistemaAntiMissil[] cacheSistemasAntiMissil = System.Array.Empty<SistemaAntiMissil>();
    private TorretaAntiaerea[] cacheTorretasAntiaereas = System.Array.Empty<TorretaAntiaerea>();
    private LancadorNaval[] cacheLancadoresNavais = System.Array.Empty<LancadorNaval>();
    private ControleSubmarino[] cacheSubmarinos = System.Array.Empty<ControleSubmarino>();
    private ControleAviaoAC130[] cacheAvioesAC130 = System.Array.Empty<ControleAviaoAC130>();
    private Renderer[] renderersDetalheVeicularDistante = System.Array.Empty<Renderer>();
    private bool[] estadoOriginalDetalheVeicular = System.Array.Empty<bool>();
    private bool detalheVeicularDistanteAplicado;

    [Header("Trilha Oficial")]
    [SerializeField] private DominioControleUnidade dominioControleAtual = DominioControleUnidade.Terrestre;
    [SerializeField] private OrdemControleUnidade ordemControleAtual = OrdemControleUnidade.Ociosa;
    [SerializeField] private bool modoCombateOficialAtivo = true;
    [SerializeField] private string executorControleAtual = "NavMeshAgent";
    [SerializeField] private bool bloqueioControleAtivo = false;
    [SerializeField] private string motivoBloqueioControle = string.Empty;
    [SerializeField] private bool bloqueioAdministrativoQuartel;
    [SerializeField] private string motivoBloqueioAdministrativoQuartel = string.Empty;
    [SerializeField, Min(0.1f)] private float intervaloEntreTentativasOrdem = 2f;
    private bool estaDesligado;
    private float _proximoLogPatrulhaRejeitadaTime = -999f;
    private float _proximoLogPreviaNavalTime = -999f;

    public bool EstaDesligado => estaDesligado;

    public void DefinirDesligado(bool desligado)
    {
        if (estaDesligado == desligado)
        {
            return;
        }

        estaDesligado = desligado;
        if (controleNavioRealista != null)
        {
            controleNavioRealista.DefinirDesligado(desligado);
        }

        var radar = GetComponent<Hegemonia.RTS.RadarUnidadeTatica>()
            ?? GetComponentInChildren<Hegemonia.RTS.RadarUnidadeTatica>(true);
        if (radar != null && desligado)
        {
            radar.DefinirRadar(false);
        }

        if (desligado)
        {
            EmitirOrdemParar();
            DefinirModoCombate(false);
            return;
        }

        DefinirModoCombate(true);
        if (agente != null && agente.enabled && agente.isOnNavMesh)
        {
            agente.isStopped = false;
        }
    }

    protected virtual void Awake()
    {
        SanearBoxCollidersComEscalaNegativa();
        if (!possuiPontoRetornoInicial)
        {
            // Veículos terrestres e navais não têm um hangar como as
            // aeronaves. Guardamos o ponto onde a unidade entrou em jogo
            // para que o comando global "Voltar" tenha um destino útil e
            // não pareça um botão sem resposta no menu satélite.
            pontoRetornoInicial = transform.position;
            possuiPontoRetornoInicial = true;
        }
        agente = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();
        animatorPossuiVelocidade = PossuiParametroFloat(animator, VelocidadeAnimatorHash);
        AudioRuntime.ConfigurarHierarquia(gameObject);
        
        // Verifica controladores externos
        helicopteroExterno = GetComponent<Helicoptero>()
            ?? GetComponentInChildren<Helicoptero>(true);
        controleAviao = GetComponent<ControleAviao>()
            ?? GetComponentInChildren<ControleAviao>(true);
        controleAviaoCaca = GetComponent<ControleAviaoCaca>()
            ?? GetComponentInChildren<ControleAviaoCaca>(true);
        lancadorMisselCaca = GetComponent<LancadorMisselCaca>();
        if (lancadorMisselCaca == null)
        {
            lancadorMisselCaca = GetComponentInChildren<LancadorMisselCaca>(true);
        }
        aviaoBombardeiro = GetComponent<AviaoBombardeiro>();
        if (aviaoBombardeiro == null)
        {
            aviaoBombardeiro = GetComponentInChildren<AviaoBombardeiro>(true);
        }
        c700TransporteAereo = GetComponent<C700TransporteAereo>()
            ?? GetComponentInChildren<C700TransporteAereo>(true);
        hovercraftTransporte = GetComponent<HovercraftTransporte>()
            ?? GetComponentInChildren<HovercraftTransporte>(true);
        // O casco é a autoridade do movimento naval. Prefabs antigos podem
        // deixar o controlador em um filho do objeto selecionável; manter a
        // busca limitada ao Awake evita custo por frame sem perder o comando.
        controleNavioRealista = GetComponent<ControleNavioRealista>()
            ?? GetComponentInChildren<ControleNavioRealista>(true);
        navegacaoInteligenteNaval = GetComponent<NavegacaoInteligenteNaval>()
            ?? GetComponentInChildren<NavegacaoInteligenteNaval>(true);
        controleSubmarino = GetComponent<ControleSubmarino>()
            ?? GetComponentInChildren<ControleSubmarino>(true);
        movimentoRealTerrestre = GetComponent<MovimentoRealTerrestre>()
            ?? GetComponentInChildren<MovimentoRealTerrestre>(true);
        navioPetroleiro = GetComponent<NavioPetroleiro>();
        c17Transporte = GetComponent<Hegemonia.Aeronaves.C17.C17TransporteController>()
            ?? GetComponentInChildren<Hegemonia.Aeronaves.C17.C17TransporteController>(true);
        identidadeIA = GetComponent<IdentidadeIA>();
        identidadeUnidade = GetComponent<IdentidadeUnidade>();
        controleOrdemMovimento = new ControleOrdemMovimentoRuntime(intervaloEntreTentativasOrdem);
        controleOrdemMovimento.EstadoAlterado += RegistrarMudancaDeEstadoDaOrdem;

        if (navegacaoInteligenteNaval != null)
        {
            navegacaoInteligenteNaval.enabled = false;
        }
        
        // Verifica se é uma unidade aérea (GENÉRICA)
        scriptVoo = GetComponent<VooHelicoptero>();
        bool temScriptAviao = c700TransporteAereo == null && (controleAviao != null || controleAviaoCaca != null);

        if (scriptVoo != null || helicopteroExterno != null || temScriptAviao)
        {
            ehAereo = true;
            if(agente != null) 
            {
                agente.enabled = false;
                agente = null; 
            }
        }
        
        // CORREÇÃO: Impede que animações do modelo (Root Motion) decolem sozinhas e deixem a seleção p/ trás
        if (animator != null)
        {
            animator.applyRootMotion = false;
        }

        AtualizarTrilhaOficial();
        ValidarConflitosDeControle();
        SincronizarModoCombateOficial();
        // O abastecedor mantém uma reserva logística própria em
        // NavioAbastecimento.combustivelTotal. Não crie uma segunda reserva
        // de consumo só porque o ControleUnidade foi adicionado pela seleção.
        bool ehNavioAbastecimento = GetComponent<NavioAbastecimento>() != null
            || GetComponentInParent<NavioAbastecimento>() != null
            || GetComponentInChildren<NavioAbastecimento>(true) != null;
        if (!ehNavioAbastecimento)
        {
            CombustivelUnidade.Garantir(gameObject);
        }

        TripulacaoUnidade.Garantir(gameObject);
        IdentidadeUnidade idUnidade = GetComponent<IdentidadeUnidade>()
            ?? GetComponentInParent<IdentidadeUnidade>()
            ?? GetComponentInChildren<IdentidadeUnidade>(true);
        if (idUnidade != null && idUnidade.teamID > 0 && idUnidade.teamID == RacaoUnidade.ObterTeamJogadorAtual())
        {
            RacaoUnidade.Garantir(gameObject);
        }

        CachearDetalheVeicularDistante();
    }

    void SanearBoxCollidersComEscalaNegativa()
    {
        BoxCollider[] boxes = GetComponentsInChildren<BoxCollider>(true);
        for (int i = 0; i < boxes.Length; i++)
        {
            BoxCollider box = boxes[i];
            if (box == null)
            {
                continue;
            }

            Vector3 scale = box.transform.lossyScale;
            if (scale.x >= 0f && scale.y >= 0f && scale.z >= 0f)
            {
                continue;
            }

            box.enabled = false;
            GameObject target = box.gameObject;
            Destroy(box);

            MeshFilter meshFilter = target.GetComponent<MeshFilter>();
            if (meshFilter == null || meshFilter.sharedMesh == null)
            {
                continue;
            }

            MeshCollider mesh = target.GetComponent<MeshCollider>();
            if (mesh == null)
            {
                mesh = target.AddComponent<MeshCollider>();
            }
            mesh.convex = true;
        }
    }

    protected virtual void Start()
    {
        CriarSelecaoVisual();
        if(anelSelecao != null) anelSelecao.SetActive(selecionado);
        posicaoWatchdogAnterior = transform.position;

        if (GetComponent<RenderizadorOrdensUnidade>() == null)
        {
            gameObject.AddComponent<RenderizadorOrdensUnidade>();
        }

        // --- CORREÇÃO DE RESPONSIVIDADE (SOLDADOS) ---
        // Se for uma unidade simples (sem scripts complexos de movimento), aplica configurações ágeis
        if (agente != null && !ehAereo && !EhUnidadeNaval())
        {
            NormalizarMascaraNavMeshTerrestre();
        }

        if (agente != null && !ehAereo &&
            !TryGetComponent<MovimentoRealTerrestre>(out _) && 
            !TryGetComponent<ControleNavioRealista>(out _) &&
            !TryGetComponent<ControleSubmarino>(out _) &&
            !TryGetComponent<NavioPetroleiro>(out _))
        {
            // É um soldado ou unidade terrestre com NavMesh simples
            agente.acceleration = 60.0f; // Aceleração instantânea
            agente.angularSpeed = 720.0f; // Giro instantâneo
            agente.autoBraking = true;
        }

        AtualizarAudioNavalSemControleDedicado();
    }

    private void NormalizarMascaraNavMeshTerrestre()
    {
        if (agente == null || !agente.enabled || ehAereo || EhUnidadeNaval())
        {
            return;
        }

        int areaWalkable = NavMesh.GetAreaFromName("Walkable");
        if (areaWalkable < 0)
        {
            return;
        }

        int mascaraWalkable = 1 << areaWalkable;
        if ((agente.areaMask & mascaraWalkable) == 0)
        {
            agente.areaMask |= mascaraWalkable;
        }
    }

    protected virtual void OnEnable()
    {
        RegistroEntidadesJogo.Register(this);
        cacheCombateSujo = true;

        if (navegacaoInteligenteNaval != null)
        {
            navegacaoInteligenteNaval.enabled = false;
        }

        AtualizarTrilhaOficial();
        SincronizarModoCombateOficial();
    }

    protected virtual void OnDisable()
    {
        RestaurarDetalheVeicularDistante();
        CancelarOrdemMovimentoExterna("unidade desativada");
        OrquestradorGlobalOrdens.LiberarUnidade(
            gameObject,
            "unidade desativada",
            Time.unscaledTime);
        RegistroEntidadesJogo.Unregister(this);
    }

    protected virtual void OnDestroy()
    {
        CancelarOrdemMovimentoExterna("unidade destruida");
        OrquestradorGlobalOrdens.LiberarUnidade(
            gameObject,
            "unidade destruida",
            Time.unscaledTime);
        if (controleOrdemMovimento != null)
        {
            controleOrdemMovimento.EstadoAlterado -= RegistrarMudancaDeEstadoDaOrdem;
        }
        RegistroEntidadesJogo.Unregister(this);
    }

    protected virtual void OnTransformChildrenChanged()
    {
        cacheCombateSujo = true;
    }

    public bool TemControleAviao => controleAviao != null && c700TransporteAereo == null;
    public bool TemControleAviaoCaca => controleAviaoCaca != null;
    public bool TemHelicopteroExterno => helicopteroExterno != null;
    public bool TemHovercraftTransporte => hovercraftTransporte != null;
    public bool TemC700TransporteAereo => c700TransporteAereo != null;
    public bool PossuiDestinoOrdenado => possuiDestinoOrdenado;
    public DominioControleUnidade DominioAtual => dominioControleAtual;
    public OrdemControleUnidade OrdemAtual => ordemControleAtual;
    public string ExecutorAtual => executorControleAtual;
    public bool ModoCombateAtivo => modoCombateOficialAtivo;
    public OrdemMovimento OrdemMovimentoAtual => controleOrdemMovimento != null ? controleOrdemMovimento.Atual : null;
    public bool PossuiOrdemMovimentoAtiva => controleOrdemMovimento != null && controleOrdemMovimento.PossuiOrdemAtiva;
    public bool BloqueioAdministrativoQuartelAtivo => bloqueioAdministrativoQuartel;

    /// <summary>
    /// Bloqueio aditivo usado pelo Quartel para impedir ordens quando nao ha
    /// militares ativos suficientes. O Quartel nao desativa o GameObject e
    /// nao assume o executor fisico da unidade.
    /// </summary>
    public void DefinirBloqueioAdministrativo(bool bloquear, string motivo)
    {
        bloqueioAdministrativoQuartel = bloquear;
        motivoBloqueioAdministrativoQuartel = bloquear ? (motivo ?? string.Empty) : string.Empty;
        if (!bloquear) return;

        CancelarOrdemEspecial(false);
        CancelarOrdemMovimentoExterna(string.IsNullOrWhiteSpace(motivoBloqueioAdministrativoQuartel)
            ? "bloqueio administrativo do Quartel"
            : motivoBloqueioAdministrativoQuartel);
        if (controleAviao != null)
        {
            controleAviao.CancelarOrdensPendentes();
        }
        LimparDestinoOrdenado();
        ordemControleAtual = OrdemControleUnidade.Parada;
    }

    private static Material _matSpritesDefaultCompartilhado;
    private static Material ObterMatSpritesDefault()
    {
        if (_matSpritesDefaultCompartilhado == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                _matSpritesDefaultCompartilhado = new Material(shader) { name = "Mat_SpritesDefault_Shared" };
            }
        }
        return _matSpritesDefaultCompartilhado;
    }

    private static MaterialPropertyBlock _propBlockGlobal;
    private static MaterialPropertyBlock ObterPropBlockGlobal()
    {
        if (_propBlockGlobal == null)
            _propBlockGlobal = new MaterialPropertyBlock();
        return _propBlockGlobal;
    }

    [Header("Visual")]
    public float tamanhoSelecao = 0f; // 0 = Automatico
    public Color corSelecao = new Color(1f, 1f, 1f, 0.4f); // Branco semi-transparente (estilo padrão)

    void CriarSelecaoVisual()
    {
        if (anelSelecao != null) return;

        // Cria o anel
        anelSelecao = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(anelSelecao.GetComponent<Collider>());
        anelSelecao.transform.SetParent(this.transform);

        // Posição: levemente acima do chão para evitar Z-Fighting
        anelSelecao.transform.localPosition = new Vector3(0, 0.05f, 0);

        // ─── CÁLCULO DE TAMANHO ───────────────────────────────────
        // IMPORTANTE: como o anel é filho do navio, o localScale é
        // multiplicado pela escala do pai. Precisamos compensar isso
        // dividindo pelo scale real do objeto pai para manter o disco
        // no tamanho correto na cena, independentemente de scale.
        float escalaParent = Mathf.Max(transform.lossyScale.x, 0.01f);

        float diametroMundo = 1.5f; // Tamanho padrão (soldado) em unidades de mundo

        if (tamanhoSelecao > 0)
        {
            diametroMundo = tamanhoSelecao;
        }
        else
        {
            // Usa raio do NavMeshAgent → já está em espaço de mundo
            if (agente != null)
            {
                diametroMundo = agente.radius * 2.5f;
            }
            // Ou bounding box do Collider (também em espaço de mundo)
            else
            {
                Collider col = GetComponent<Collider>();
                if (col != null) diametroMundo = col.bounds.size.x * 1.2f;
            }
        }

        // Converte tamanho de mundo → local (divide pela escala do pai)
        float diametroLocal = diametroMundo / escalaParent;

        // Aplica escala (Y achatado para parecer disco)
        anelSelecao.transform.localScale = new Vector3(diametroLocal, 0.02f / escalaParent, diametroLocal);

        // Material e Cor usando sharedMaterial e MaterialPropertyBlock para evitar duplicação em RAM
        Renderer rend = anelSelecao.GetComponent<Renderer>();
        if (rend != null)
        {
            rend.sharedMaterial = ObterMatSpritesDefault();
            var block = ObterPropBlockGlobal();
            rend.GetPropertyBlock(block);
            block.SetColor("_Color", corSelecao);
            rend.SetPropertyBlock(block);
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    void Update()
    {
        if (Hegemonia.RTS.RTSSimulationClock.SimulacaoPausada) return;
        if (estaDesligado && !selecionado) return;
        long inicioUpdate = InfraPerformanceGameplay.MarcarInicioMedicao();
        AtualizarEstadoOtimizacao();
        AtualizarDetalheVeicularDistante();
        if (DeveAdiarTickTaticoDistante())
        {
            InfraPerformanceGameplay.RegistrarTempoDecorrido(CategoriaBudgetGameplay.Terra, inicioUpdate);
            return;
        }

        if (!Hegemonia.RTS.RTSInputBindings.IsTextEntryFocused()
            && selecionado && EhUnidadeNaval()
            && (MenuComandoController.Instancia == null || !MenuComandoController.Instancia.MenuAberto)
            && !QuartelMenuUIController.EntradaGlobalBloqueada
            && !MenuGoverno.EstaAberto)
        {
            bool ePortaAvioes = GetComponent<GerenciadorPortaAvioes>() != null
                || GetComponentInChildren<GerenciadorPortaAvioes>(true) != null;
            if (!ePortaAvioes && Input.GetKeyDown(KeyCode.O))
                MenuCombateNaval.Alternar(this);

            LancadorNaval lancador = GetComponent<LancadorNaval>()
                ?? GetComponentInChildren<LancadorNaval>(true);
            if (!ePortaAvioes && lancador != null && Input.GetKeyDown(KeyCode.I))
                MenuCombateNaval.CiclarModoLancador(this);
        }

        // 0. Desenha a linha de caminho (Rota) se estiver selecionado, para todos os tipos (Terra/Ar/Mar)
        if (selecionado || InfraPerformanceGameplay.DeveExecutar(this, ref proximoRefreshVisualCaminho, InfraPerformanceGameplay.ResolverIntervalo(0.10f, estadoOtimizacao, false, true)))
        {
            AtualizarVisualCaminho();
        }

        if (c17Transporte != null) return;

        // SE TIVER HELICOPTER CONTROLLER: NÃO FAZ NADA DE MOVIMENTO AQUI
        // Deixa o outro script cuidar de tudo, este fica só para Seleção/Identidade
        if (helicopteroExterno != null) return;

        float velocidadeAtual = 0f;

        // 1. Lógica Aérea (Movimento Reto)
        if (ehAereo && voando)
        {
            // Move em linha reta X/Z
            Vector3 direcao = destinoAereo - transform.position;
            direcao.y = 0; // Ignora altura no cálculo de direção (mantém altura atual ou ajusta depois)

            if (direcao.magnitude > 0.5f)
            {
                // Rotação
                Quaternion rotacaoAlvo = Quaternion.LookRotation(direcao);
                transform.rotation = Quaternion.Slerp(transform.rotation, rotacaoAlvo, Time.deltaTime * 5f);

                // Movimento
                transform.position += transform.forward * velocidadeVoo * multiplicadorVelocidadeComandoHud * Time.deltaTime;
                velocidadeAtual = velocidadeVoo * multiplicadorVelocidadeComandoHud;
            }
            else
            {
                // Chegou
                voando = false;
                velocidadeAtual = 0f;
            }
            
            // Passa a velocidade para o script de voo (para inclinar)
            if(scriptVoo != null) scriptVoo.SetVelocidadeAtual(velocidadeAtual);
        }
        // 2. Lógica Terrestre (NavMesh)
        else if (agente != null && agente.enabled)
        {
            velocidadeAtual = agente.velocity.magnitude;

            // --- CORREDOR NULO (Alfândega e Imigração) ---
            if (GerenteDeTerritorio.Instancia != null && Time.unscaledTime >= proximaVerificacaoTerritorio)
            {
                // Busca a identidade, se não achar retorna 0.
                proximaVerificacaoTerritorio = Time.unscaledTime + 0.35f;
                int teamMeu = identidadeIA != null ? identidadeIA.teamID
                    : (identidadeUnidade != null ? identidadeUnidade.teamID : 0);
                
                // Só processa checagem para times diferentes do Player (1)
                if (teamMeu != 0 && teamMeu != 1)
                {
                    int donoAtual = GerenteDeTerritorio.Instancia.ObterDonoDoPonto(transform.position);

                    // Acabou de entrar na terra do jogador
                    if (donoAtual == 1 && ultimoDonoChao != 1)
                    {
                        if (!vistoAprovado && !aguardandoVisto)
                        {
                            aguardandoVisto = true;
                            if (SistemaConsulado.Instancia != null)
                            {
                                SistemaConsulado.Instancia.SolicitarEntrada(this);
                            }
                        }
                    }
                    // Se saiu do país (ex. voltou pro próprio país ou área neutra)
                    else if (donoAtual != 1 && ultimoDonoChao == 1)
                    {
                        vistoAprovado = false; 
                        aguardandoVisto = false;
                    }

                    ultimoDonoChao = donoAtual;

                    // Bloqueia movimento se estiver na terra do player sem visto (e aguardando)
                    if (donoAtual == 1 && !vistoAprovado && aguardandoVisto)
                    {
                        if (agente.isOnNavMesh) agente.isStopped = true;
                    }
                    else
                    {
                        if (agente.isOnNavMesh) agente.isStopped = false;
                    }
                }
            }
        }

        if (possuiDestinoOrdenado)
        {
            float distanciaAoDestino = (transform.position - ultimoDestinoOrdenado).magnitude;
            float toleranciaChegada = 3f;

            // O executor aéreo considera a missão alcançada dentro da margem
            // horizontal configurada (não exige que o modelo atravesse o
            // waypoint exato). Sem esta ponte, a aeronave chegava corretamente
            // ao setor, mas a ordem central permanecia ativa e o watchdog podia
            // reenviar o mesmo destino a cada ciclo. Patrulhas continuam fora
            // desta regra porque seus pontos são deliberadamente cíclicos.
            bool ordemPatrulha = controleOrdemMovimento != null
                && controleOrdemMovimento.PossuiOrdemAtiva
                && controleOrdemMovimento.Atual.Tipo == TipoOrdemMovimento.Patrulha;
            if (controleAviao != null
                && !ordemPatrulha
                && controleAviao.estadoAtual == ControleAviao.EstadoAviao.EmMissao)
            {
                Vector3 diferencaAerea = transform.position - ultimoDestinoOrdenado;
                diferencaAerea.y = 0f;
                toleranciaChegada = Mathf.Max(
                    toleranciaChegada,
                    controleAviao.margemChegadaMissao);
                distanciaAoDestino = diferencaAerea.magnitude;
            }

            if (agente != null && agente.enabled)
            {
                toleranciaChegada = Mathf.Max(toleranciaChegada, agente.stoppingDistance + 1.5f);
            }

            if (distanciaAoDestino <= toleranciaChegada)
            {
                ConcluirOrdemMovimento("destino alcancado");
            }
        }

        // Replanejamento/recuperacao nao precisa disputar CPU a cada frame em
        // tropas distantes: o NavMesh continua movendo visualmente entre ticks.
        float intervaloRecuperacao = InfraPerformanceGameplay.ResolverIntervalo(0.35f, estadoOtimizacao, true, true);
        if (InfraPerformanceGameplay.DeveExecutar(this, ref estadoOtimizacao.proximoTickPath, intervaloRecuperacao))
        {
            RecuperarMovimentoTerrestreSeNecessario();
        }

        float intervaloWatchdog = InfraPerformanceGameplay.ResolverIntervalo(IntervaloWatchdogOrdem, estadoOtimizacao, false, true);
        if (InfraPerformanceGameplay.DeveExecutar(this, ref estadoOtimizacao.proximoTickWatchdog, intervaloWatchdog))
        {
            long inicioWatchdog = InfraPerformanceGameplay.MarcarInicioMedicao();
            AtualizarWatchdogOrdem();
            InfraPerformanceGameplay.RegistrarTempoDecorrido(CategoriaBudgetGameplay.Formacao, inicioWatchdog);
        }

        // 3. Controle de Animação (Genérico)
        if (animatorPossuiVelocidade && animator != null && animator.runtimeAnimatorController != null)
        {
            animator.SetFloat(VelocidadeAnimatorHash, velocidadeAtual);
        }

        // 4. Controle de Movimento pelo Mouse (se selecionado)
        // DESLIGADO AGORA: O GerenteSelecao controla o movimento em grupo!
        /*
        if (Input.GetMouseButtonDown(1) && selecionado)
        {
            MoverParaMouse();
        }
        */

        InfraPerformanceGameplay.RegistrarTempoDecorrido(CategoriaBudgetGameplay.Terra, inicioUpdate);
    }

    private static bool PossuiParametroFloat(Animator alvo, int parametroHash)
    {
        if (alvo == null || alvo.runtimeAnimatorController == null)
        {
            return false;
        }

        AnimatorControllerParameter[] parametros = alvo.parameters;
        for (int i = 0; i < parametros.Length; i++)
        {
            AnimatorControllerParameter parametro = parametros[i];
            if (parametro.nameHash == parametroHash && parametro.type == AnimatorControllerParameterType.Float)
            {
                return true;
            }
        }

        return false;
    }

    void MoverParaMouse()
    {
        Ray raio = Camera.main.ScreenPointToRay(Input.mousePosition);
        RaycastHit pontoDeColisao;

        if (Physics.Raycast(raio, out pontoDeColisao))
        {
            MoverParaPonto(pontoDeColisao.point);
        }
    }

    // Sobrecarga para SendMessage da IA (que não suporta parâmetros opcionais)
    public void MoverParaPonto(Vector3 destino)
    {
        EmitirOrdemMover(destino, true);
    }

    // COMANDO AUTOMÁTICO (Usado pela fábrica e IA)
    public void MoverParaPonto(Vector3 destino, bool cancelarComportamentos = true)
    {
        EmitirOrdemMover(destino, cancelarComportamentos);
    }

    public bool EmitirOrdemMover(Vector3 destino, bool cancelarComportamentos = true)
    {
        return EmitirOrdemMovimentoInterna(
            destino,
            cancelarComportamentos,
            null,
            nameof(ControleUnidade),
            InferirTipoOrdemMovimento());
    }

    /// <summary>
    /// Retorna uma unidade terrestre ou naval ao ponto em que ela foi criada
    /// na partida. Aeronaves possuem fluxo próprio para aeroportos/hangares e
    /// são tratadas pelo menu antes desta rota genérica.
    /// </summary>
    public bool EmitirOrdemRetornarAoPontoInicial()
    {
        if (!possuiPontoRetornoInicial)
        {
            pontoRetornoInicial = transform.position;
            possuiPontoRetornoInicial = true;
        }

        string id = "retorno-inicial:" + GetInstanceID();
        return EmitirOrdemMovimento(
            pontoRetornoInicial,
            nameof(ControleUnidade),
            InferirTipoOrdemMovimento(),
            true,
            id);
    }

    /// <summary>
    /// Entrada para executores locais de logística ou de um domínio específico.
    /// O dono e o ID ficam registrados para que o mesmo controlador possa
    /// reemitir de forma idempotente sem disputar a unidade com outro executor.
    /// </summary>
    public bool EmitirOrdemMovimento(
        Vector3 destino,
        string dono,
        TipoOrdemMovimento tipo,
        bool cancelarComportamentos = true,
        string id = null)
    {
        return EmitirOrdemMovimentoInterna(destino, cancelarComportamentos, id, dono, tipo);
    }

    public bool EmitirOrdemMovimento(Vector3 destino, string dono, bool cancelarComportamentos, string id)
    {
        return EmitirOrdemMovimento(destino, dono, InferirTipoOrdemMovimento(), cancelarComportamentos, id);
    }

    public bool CancelarOrdemSePertenceA(string dono, string idPrefixo)
    {
        OrdemMovimento ordem = OrdemMovimentoAtual;
        if (!PossuiOrdemMovimentoAtiva || ordem == null
            || string.IsNullOrWhiteSpace(dono)
            || string.IsNullOrWhiteSpace(idPrefixo)
            || string.IsNullOrWhiteSpace(ordem.Id)
            || !string.Equals(ordem.Dono, dono, System.StringComparison.Ordinal)
            || !ordem.Id.StartsWith(idPrefixo + ":", System.StringComparison.Ordinal))
        {
            return false;
        }

        EmitirOrdemParar();
        return true;
    }

    private bool TryExpandNavalPatrolRoute(
        IList<Vector3> pontos,
        out List<Vector3> rotaExpandida,
        out string motivo)
    {
        rotaExpandida = new List<Vector3>(Mathf.Max(12, pontos != null ? pontos.Count * 3 : 12));
        motivo = string.Empty;
        if (pontos == null || pontos.Count == 0)
        {
            motivo = "patrulha sem pontos";
            return false;
        }

        float nivelMar = NavalPlacementResolver.ResolveSeaLevel();
        Vector3 origem = transform.position;
        origem.y = nivelMar;
        Vector3 cursor = origem;
        List<Vector3> âncoras = new List<Vector3>(pontos.Count);
        for (int i = 0; i < pontos.Count; i++)
        {
            Vector3 ponto = pontos[i];
            ponto.y = nivelMar;
            if (!NavalPlacementResolver.IsWaterAtPosition(ponto))
            {
                motivo = "ponto de patrulha fora da água";
                return false;
            }

            if (âncoras.Count == 0 || Vector3.Distance(âncoras[âncoras.Count - 1], ponto) > 2f)
            {
                âncoras.Add(ponto);
            }
        }

        if (âncoras.Count == 0)
        {
            motivo = "nenhum ponto de água utilizável";
            return false;
        }

        // Expande cada perna com o mesmo A* marítimo usado pelo controlador
        // físico. A volta ao primeiro ponto também é validada, pois o ciclo de
        // patrulha é fechado pelo executor universal.
        for (int i = 0; i < âncoras.Count; i++)
        {
            if (!NavalPlacementResolver.TryBuildWaterRoute(cursor, âncoras[i], 18f, out List<Vector3> perna))
            {
                motivo = "não existe corredor contínuo de água até o ponto " + (i + 1);
                return false;
            }

            AdicionarPontosMaritimosSemDuplicata(rotaExpandida, perna);
            cursor = âncoras[i];
        }

        List<Vector3> fechamento = null;
        if (âncoras.Count > 1
            && !NavalPlacementResolver.TryBuildWaterRoute(cursor, âncoras[0], 18f, out fechamento))
        {
            motivo = "não existe corredor contínuo de água para fechar a patrulha";
            return false;
        }

        if (âncoras.Count > 1)
        {
            AdicionarPontosMaritimosSemDuplicata(rotaExpandida, fechamento);
        }

        return rotaExpandida.Count > 0;
    }

    private static void AdicionarPontosMaritimosSemDuplicata(List<Vector3> destino, IList<Vector3> pontos)
    {
        if (destino == null || pontos == null) return;
        for (int i = 0; i < pontos.Count; i++)
        {
            Vector3 ponto = pontos[i];
            if (destino.Count == 0 || Vector3.Distance(destino[destino.Count - 1], ponto) > 2f)
            {
                destino.Add(ponto);
            }
        }
    }

    private bool EmitirOrdemMovimentoInterna(
        Vector3 destino,
        bool cancelarComportamentos,
        string id,
        string dono,
        TipoOrdemMovimento tipo)
    {
        ultimoMotivoRecusaOrdem = string.Empty;

        if (!TripulacaoUnidade.UnidadeEstaOperacional(gameObject))
        {
            ultimoMotivoRecusaOrdem = "unidade inoperante (sem tripulação)";
            DefinirDesligado(true);
            return false;
        }

        // Resolve coastal water clicks before validating the route's fuel
        // autonomy. Otherwise a valid shore approach is rejected based on the
        // unreachable point on the submerged shelf instead of the land edge.
        if (!EhUnidadeNaval() && !ehAereo && hovercraftTransporte == null
            && RegistroSuperficieMapa.TryClassify(
                destino,
                out ClassificacaoSuperficieMapa superficieDestinoBruto,
                out _)
            && superficieDestinoBruto == ClassificacaoSuperficieMapa.Agua
            && TentarProjetarDestinoCosteiroTerrestre(destino, out Vector3 destinoCosteiro))
        {
            destino = destinoCosteiro;
        }

        if (DestinoTerrestreBloqueadoPorDesmilitarizacao(destino))
        {
            DefinirMotivoRecusaOrdem("destino em região desmilitarizada");
            DiagnosticoDesempenhoJogo.RegistrarEvento(
                "OrdemRecusada",
                $"{name}: ordem terrestre recusada para uma zona desmilitarizada");
            return false;
        }

        if (c17Transporte != null)
        {
            DefinirMotivoRecusaOrdem("transporte C-17 deve receber ordem pelo aeroporto");
            Debug.LogWarning($"[C17] Movimento generico recusado para {name}; ordem deve vir do aeroporto.");
            return false;
        }

        // O pouso já possui uma sequência própria de aproximação, waypoints,
        // vaga e serviço. Recuse antes de registrar a ordem universal; se a
        // verificação ficasse só em ControleAviao, o controlador central
        // poderia limpar o alvo/combate atual mesmo com a nova ordem rejeitada.
        if (controleAviao != null
            && (controleAviao.estadoAtual == ControleAviao.EstadoAviao.Pousando
                || controleAviao.estadoAtual == ControleAviao.EstadoAviao.RetornandoPraVaga))
        {
            DefinirMotivoRecusaOrdem("aeronave está concluindo o pouso");
            DiagnosticoDesempenhoJogo.RegistrarEvento(
                "OrdemRecusada",
                $"{name}: mover recusado durante a sequência de pouso");
            return false;
        }

        AtualizarTrilhaOficial();
        AtualizarEstadoDeBloqueio();
        if (bloqueioControleAtivo && !PodeMoverSemTripulacao())
        {
            DefinirMotivoRecusaOrdem("controle bloqueado: " + motivoBloqueioControle);
            DiagnosticoDesempenhoJogo.RegistrarEvento("OrdemRecusada", $"{name}: mover bloqueado ({motivoBloqueioControle})");
            return false;
        }

        string idFinal = string.IsNullOrWhiteSpace(id)
            ? ObterOuCriarIdOrdemMovimento("movimento", destino, tipo)
            : id;
        if (controleAviao != null && c700TransporteAereo == null)
        {
            destino.y = Mathf.Max(
                destino.y,
                controleAviao.altitudeVoo,
                controleAviao.AltitudeMinimaVooEfetiva,
                60f);
        }
        bool foiIdempotente;
        if (!TentarPrepararOrdemMovimento(
                idFinal,
                dono,
                destino,
                tipo,
                out foiIdempotente))
        {
            DefinirMotivoRecusaOrdem("a ordem não pôde ser registrada pelo controlador central");
            return false;
        }

        if (foiIdempotente)
        {
            // Um clique no mesmo destino da escolta ainda substitui a ordem de seguir.
            if (cancelarComportamentos && ordemControleAtual == OrdemControleUnidade.Seguindo && EhUnidadeNaval())
            {
                CancelarOrdemEspecial(false);
                ordemControleAtual = OrdemControleUnidade.Movendo;
                DefinirAlvoPrioritario(null);
            }

            // A patrulha reserva uma ordem global para toda a rota antes de
            // o executor universal designar a primeira perna. Quando o
            // primeiro waypoint coincide com o destino registrado, a
            // idempotência é correta para o registro, mas ainda precisamos
            // entregar esse ponto ao executor físico (NavMesh/navio/avião).
            bool primeiraPernaPatrulhaPendente = !cancelarComportamentos
                && tipo == TipoOrdemMovimento.Patrulha
                && ordemControleAtual == OrdemControleUnidade.Patrulhando
                && controleOrdemMovimento != null
                && controleOrdemMovimento.Atual != null
                && controleOrdemMovimento.Atual.Tipo == TipoOrdemMovimento.Patrulha
                && Vector3.Distance(controleOrdemMovimento.Atual.Destino, destino) <= 0.01f;
            if (primeiraPernaPatrulhaPendente)
            {
                if (!ExecutarMoverParaPonto(destino, false))
                {
                    return false;
                }

                controleOrdemMovimento.ComecarMonitoramento(Time.unscaledTime);
            }

            return true;
        }

        if (!PossuiAutonomiaTerrestreParaDestino(destino))
        {
            DefinirMotivoRecusaOrdem("autonomia de combustível insuficiente para o destino");
            controleOrdemMovimento.Falhar("autonomia de combustível insuficiente", Time.unscaledTime);
            LimparDestinoOrdenado();
            return false;
        }

        OrdemControleUnidade ordemAntesDaExecucao = ordemControleAtual;
        if (cancelarComportamentos || (ordemControleAtual != OrdemControleUnidade.Patrulhando && ordemControleAtual != OrdemControleUnidade.Seguindo))
        {
            ordemControleAtual = OrdemControleUnidade.Movendo;
            DefinirAlvoPrioritario(null);
        }

        if (!ExecutarMoverParaPonto(destino, cancelarComportamentos))
        {
            string motivoExecucao = string.IsNullOrWhiteSpace(ultimoMotivoRecusaOrdem)
                ? "executor de movimento recusou o destino"
                : ultimoMotivoRecusaOrdem;
            DefinirMotivoRecusaOrdem(motivoExecucao);
            controleOrdemMovimento.Falhar(motivoExecucao, Time.unscaledTime);
            LimparDestinoOrdenado();
            // A preparação da ordem acontece antes de chamar o executor aéreo.
            // Se ele recusar (pista/base inválida, combustível ou estado de
            // pouso), não deixe a fachada aparentar que ainda está movendo.
            ordemControleAtual = cancelarComportamentos
                ? OrdemControleUnidade.Ociosa
                : ordemAntesDaExecucao;
            return false;
        }

        controleOrdemMovimento.ComecarMonitoramento(Time.unscaledTime);
        DiagnosticoDesempenhoJogo.IncrementarContadorMetrica("orders_emitted");
        return true;
    }

    public bool EmitirOrdemParar()
    {
        AtualizarTrilhaOficial();
        AtualizarEstadoDeBloqueio();
        if (controleNavioRealista == null)
        {
            CancelarOrdemEspecial(false);
            CancelarOrdemMovimentoExterna("ordem parada");
        }
        DefinirModoCombate(false);
        DefinirAlvoPrioritario(null);

        bool alterouAlgo = false;

        if (ehAereo)
        {
            voando = false;
            alterouAlgo = true;
        }

        if (c700TransporteAereo != null)
        {
            c700TransporteAereo.CancelarModoAereo();
            alterouAlgo = true;
        }

        var c17Script = c17Transporte;
        if (c17Script != null)
        {
            c17Script.CancelarOrdemExterna();
            alterouAlgo = true;
        }
        else if (controleAviao != null)
        {
            controleAviao.CancelarOrdensPendentes();
            controleAviao.ordemParaRetorno = true;
            alterouAlgo = true;
        }

        if (helicopteroExterno != null)
        {
            helicopteroExterno.destino = transform.position;
            alterouAlgo = true;
        }

        if (controleAviaoCaca != null && controleAviao == null)
        {
            controleAviaoCaca.DefinirDestino(transform.position + transform.forward * 250f);
            alterouAlgo = true;
        }

        if (agente == null)
        {
            agente = GetComponent<NavMeshAgent>();
        }

        if (agente != null && agente.enabled)
        {
            if (agente.isOnNavMesh)
            {
                agente.ResetPath();
                agente.isStopped = true;
            }

            alterouAlgo = true;
        }

        if (controleNavioRealista != null)
        {
            controleNavioRealista.AncorarOuPararTatico(true);
            alterouAlgo = true;
        }
        else if (controleSubmarino != null)
        {
            controleSubmarino.PararNavegacao();
            alterouAlgo = true;
        }

        LimparDestinoOrdenado();
        ordemControleAtual = OrdemControleUnidade.Parada;
        return alterouAlgo;
    }

    public bool EmitirOrdemRecuar(Vector3 origemAmeaca, float distancia = 40f, bool cancelarComportamentos = true)
    {
        Vector3 direcaoRecuo = transform.position - origemAmeaca;
        direcaoRecuo.y = 0f;

        if (direcaoRecuo.sqrMagnitude < 0.01f)
        {
            direcaoRecuo = -transform.forward;
            direcaoRecuo.y = 0f;
        }

        Vector3 destinoRecuo = transform.position + direcaoRecuo.normalized * Mathf.Max(5f, distancia);
        bool emitiu = EmitirOrdemMover(destinoRecuo, cancelarComportamentos);
        if (emitiu)
        {
            ordemControleAtual = OrdemControleUnidade.Recuando;
        }

        return emitiu;
    }

    public bool EmitirOrdemPatrulha(IList<Vector3> pontosPatrulha)
    {
        return EmitirOrdemPatrulha(pontosPatrulha, null, null);
    }

    /// <summary>
    /// Emite uma rota de patrulha preservando a identidade do sistema que a
    /// solicitou. Isso permite que missões estratégicas acompanhem e cancelem
    /// a rota sem assumir a propriedade de ordens de outras unidades.
    /// </summary>
    public bool EmitirOrdemPatrulha(IList<Vector3> pontosPatrulha, string dono, string id)
    {
        if (estaDesligado)
        {
            DefinirDesligado(false);
        }

        ultimoMotivoRecusaOrdem = string.Empty;
        if (pontosPatrulha == null || pontosPatrulha.Count == 0)
        {
            return RecusarPatrulha("rota sem pontos");
        }

        for (int i = 0; i < pontosPatrulha.Count; i++)
        {
            if (DestinoTerrestreBloqueadoPorDesmilitarizacao(pontosPatrulha[i]))
            {
                return RecusarPatrulha("rota inclui região desmilitarizada");
            }
        }

        if (NavalPlacementResolver.IsLogisticsVessel(gameObject))
        {
            return RecusarPatrulha("unidade logística");
        }

        // A patrulha também precisa passar pela mesma trava operacional da
        // missão pontual. Sem esta validação, helicópteros e aeronaves que já
        // estavam sem combustível registravam a ordem no watchdog, mas o
        // executor não conseguia sequer iniciar a decolagem.
        if (controleAviao != null
            && !controleAviao.PodeIgnorarFaltaDeCombustivel()
            && !CombustivelUnidade.PodeOperarObjeto(gameObject))
        {
            return RecusarPatrulha("sem combustível operacional");
        }

        if (helicopteroExterno != null
            && !CombustivelUnidade.PodeOperarObjeto(gameObject))
        {
            return RecusarPatrulha("helicóptero sem combustível operacional");
        }

        AtualizarTrilhaOficial();

        // Mesma proteção do movimento pontual: uma patrulha nova não pode
        // interromper a aproximação final nem deixar a ordem oficial apontar
        // para um voo que o executor aéreo recusou.
        if (controleAviao != null
            && (controleAviao.estadoAtual == ControleAviao.EstadoAviao.Pousando
                || controleAviao.estadoAtual == ControleAviao.EstadoAviao.RetornandoPraVaga))
        {
            return RecusarPatrulha("aeronave concluindo pouso");
        }

        List<Vector3> rotaFinal = new List<Vector3>(pontosPatrulha);
        if (controleAviao != null && c700TransporteAereo == null)
        {
            float altitudePatrulha = Mathf.Max(
                controleAviao.altitudeVoo,
                controleAviao.AltitudeMinimaVooEfetiva,
                60f);
            for (int i = 0; i < rotaFinal.Count; i++)
            {
                Vector3 ponto = rotaFinal[i];
                ponto.y = Mathf.Max(ponto.y, altitudePatrulha);
                rotaFinal[i] = ponto;
            }
        }

        // Patrulha naval só pode receber pontos na água. O clique pode ter
        // atingido uma ilha, um collider de construção ou a altura da onda;
        // normalizar aqui evita que um ponto inválido trave o ciclo inteiro.
        if (EhUnidadeNaval())
        {
            float nivelMar = NavalPlacementResolver.ResolveSeaLevel();
            for (int i = rotaFinal.Count - 1; i >= 0; i--)
            {
                Vector3 ponto = rotaFinal[i];
                ponto.y = nivelMar;
                if (!NavalPlacementResolver.IsWaterAtPosition(ponto))
                {
                    // A IA costuma indicar um objetivo estratégico em terra.
                    // Navios devem patrulhar a faixa marítima mais próxima, em
                    // vez de perder a rota inteira por causa desse ponto.
                    if (NavalPlacementResolver.TryResolveNearestWaterPoint(ponto, 900f, out Vector3 pontoNaAgua))
                    {
                        ponto = pontoNaAgua;
                        ponto.y = nivelMar;
                    }
                    else
                    {
                        rotaFinal.RemoveAt(i);
                        continue;
                    }
                }

                rotaFinal[i] = ponto;
            }

            if (rotaFinal.Count == 0)
            {
                return RecusarPatrulha("nenhum ponto naval navegável");
            }

            if (!NavalPlacementResolver.IsNavalPatrolCapable(
                    identidadeUnidade,
                    this,
                    out string motivoPatrulhaNaval))
            {
                return RecusarPatrulha(motivoPatrulhaNaval);
            }

            if (TryExpandNavalPatrolRoute(rotaFinal, out List<Vector3> rotaMaritimaExpandida, out string motivoRota))
            {
                rotaFinal = rotaMaritimaExpandida;
            }
            else
            {
                // O executor naval já recalcula cada perna quando chega ao
                // próximo ponto. Não recuse a patrulha inteira só porque a
                // prévia A* não conseguiu fechar todas as pernas de uma vez;
                // isso era especialmente comum nas rotas emitidas pela IA e
                // no primeiro clique do Menu Satélite.
                if (Time.unscaledTime >= _proximoLogPreviaNavalTime)
                {
                    _proximoLogPreviaNavalTime = Time.unscaledTime + 20f;
                    Debug.LogWarning($"[Patrulha][{name}] prévia naval incompleta ({motivoRota}); usando âncoras de água e deixando o controlador recalcular cada perna.");
                }
            }
        }

        // O ponto atual nunca faz parte da rota designada. A decolagem e o
        // executor terrestre já conhecem a posição de origem; inserir um
        // ponto sintético aqui fazia a aeronave iniciar uma missão mirando a
        // própria vaga/posição anterior e dava a impressão de que o novo
        // clique do Menu Satélite tinha sido ignorado.

        string assinaturaRota = CalcularAssinaturaRota(rotaFinal);
        string donoOrdem = string.IsNullOrWhiteSpace(dono) ? nameof(ControleUnidade) : dono;
        string idOrdem = string.IsNullOrWhiteSpace(id)
            ? ObterOuCriarIdOrdemPatrulha(assinaturaRota)
            : id;
        bool ordemPatrulhaIdempotente;
        if (!TentarPrepararOrdemMovimento(
                idOrdem,
                donoOrdem,
                rotaFinal[0],
                TipoOrdemMovimento.Patrulha,
                out ordemPatrulhaIdempotente))
        {
            return RecusarPatrulha("preparação da ordem de movimento falhou");
        }

        if (ordemPatrulhaIdempotente)
        {
            // Mesmo uma rota idêntica pode estar substituindo um modo de
            // combate antigo. Reaplica a entrada do executor moderno para
            // limpar esse modo sem iniciar uma segunda coroutine.
            if (controleAviao != null)
            {
                if (!controleAviao.ReceberOrdemPatrulha(rotaFinal))
                {
                    string motivo = string.IsNullOrWhiteSpace(controleAviao.UltimoMotivoRecusaOrdem)
                        ? "executor aéreo recusou a patrulha idempotente"
                        : controleAviao.UltimoMotivoRecusaOrdem;
                    return FalharPatrulhaRegistrada(motivo);
                }
            }
            return true;
        }

        assinaturaPatrulhaAtual = assinaturaRota;

        // O vinculo com aeroporto controla pouso e abastecimento, mas nao pode
        // impedir uma ordem manual enviada pelo menu satelite.
        if (helicopteroExterno != null)
        {
            CancelarOrdemEspecial(false);
            helicopteroExterno.IniciarPatrulhaAeroporto(rotaFinal);
            ordemControleAtual = OrdemControleUnidade.Patrulhando;
            controleOrdemMovimento.ComecarMonitoramento(Time.unscaledTime);
            DiagnosticoDesempenhoJogo.IncrementarContadorMetrica("orders_emitted");
            return true;
        }

        // O avião moderno já possui o próprio ciclo de decolagem, patrulha,
        // retorno e abastecimento. Não anexe a patrulha universal junto dele:
        // os dois sistemas acabavam reenviando destinos diferentes.
        if (controleAviao != null)
        {
            AtualizarEstadoDeBloqueio();
            if (bloqueioControleAtivo && !PodeMoverSemTripulacao())
            {
                RecusarPatrulha("bloqueio de controle: " + motivoBloqueioControle);
                controleOrdemMovimento.Falhar(motivoBloqueioControle, Time.unscaledTime);
                return false;
            }

            CancelarOrdemEspecial(false);
            ordemControleAtual = OrdemControleUnidade.Patrulhando;
            if (!controleAviao.ReceberOrdemPatrulha(rotaFinal))
            {
                string motivo = string.IsNullOrWhiteSpace(controleAviao.UltimoMotivoRecusaOrdem)
                    ? "executor aéreo recusou a patrulha"
                    : controleAviao.UltimoMotivoRecusaOrdem;
                return FalharPatrulhaRegistrada(motivo);
            }
            controleOrdemMovimento.ComecarMonitoramento(Time.unscaledTime);
            DiagnosticoDesempenhoJogo.IncrementarContadorMetrica("orders_emitted");
            return true;
        }

        AtualizarEstadoDeBloqueio();
        if (bloqueioControleAtivo && !PodeMoverSemTripulacao())
        {
            RecusarPatrulha("bloqueio de controle: " + motivoBloqueioControle);
            controleOrdemMovimento.Falhar(motivoBloqueioControle, Time.unscaledTime);
            return false;
        }

        CancelarOrdemEspecial(false);

        ComportamentoPatrulhaUniversal patrulha = GetComponent<ComportamentoPatrulhaUniversal>();
        if (patrulha == null)
        {
            patrulha = gameObject.AddComponent<ComportamentoPatrulhaUniversal>();
        }

        patrulha.Configurar(rotaFinal);
        if (controleAviao != null)
        {
            controleAviao.RegistrarPatrulha(rotaFinal);
            if (controleAviao.estadoAtual == ControleAviao.EstadoAviao.ProntoNoPatio)
            {
                controleAviao.IniciarMissaoCompleta(rotaFinal[0]);
            }
        }
        ordemControleAtual = OrdemControleUnidade.Patrulhando;
        controleOrdemMovimento.ComecarMonitoramento(Time.unscaledTime);
        DiagnosticoDesempenhoJogo.IncrementarContadorMetrica("orders_emitted");
        return true;
    }

    private bool RecusarPatrulha(string motivo)
    {
        string detalhe = string.IsNullOrWhiteSpace(motivo) ? "motivo não informado" : motivo;
        DefinirMotivoRecusaOrdem(detalhe);
        DiagnosticoDesempenhoJogo.RegistrarEvento(
            "OrdemRecusada",
            $"{name}: patrulha recusada ({detalhe}) ordem={ordemControleAtual}");
        if (Time.unscaledTime >= _proximoLogPatrulhaRejeitadaTime)
        {
            _proximoLogPatrulhaRejeitadaTime = Time.unscaledTime + 20f;
            Debug.LogWarning($"[Patrulha][{name}] rejeitada por {detalhe}; ordem atual={ordemControleAtual}.");
        }
        return false;
    }

    private bool FalharPatrulhaRegistrada(string motivo)
    {
        string detalhe = string.IsNullOrWhiteSpace(motivo) ? "executor recusou a patrulha" : motivo;
        RecusarPatrulha(detalhe);
        if (controleOrdemMovimento != null)
        {
            controleOrdemMovimento.Falhar(detalhe, Time.unscaledTime);
        }

        // A preparação global/local já aconteceu antes de chamar o executor
        // aéreo. Se ele recusar, limpe também o watchdog e o destino visual;
        // caso contrário a unidade ficava ociosa, mas ainda parecia possuir
        // uma ordem de patrulha ativa para os próximos ciclos.
        LimparDestinoOrdenado();
        assinaturaPatrulhaAtual = string.Empty;
        ordemControleAtual = OrdemControleUnidade.Ociosa;
        return false;
    }

    public bool EmitirOrdemSeguir(Transform alvo)
    {
        return EmitirOrdemSeguir(alvo, -1f);
    }

    public bool EmitirOrdemSeguir(Transform alvo, float distanciaSeguimento)
    {
        if (alvo == null || !alvo.gameObject.activeInHierarchy || alvo.IsChildOf(transform))
        {
            return false;
        }

        if (DestinoTerrestreBloqueadoPorDesmilitarizacao(alvo.position))
        {
            DiagnosticoDesempenhoJogo.RegistrarEvento(
                "OrdemRecusada",
                $"{name}: seguir recusado para uma zona desmilitarizada");
            return false;
        }

        AtualizarTrilhaOficial();
        AtualizarEstadoDeBloqueio();
        if (bloqueioControleAtivo && !PodeMoverSemTripulacao())
        {
            DiagnosticoDesempenhoJogo.RegistrarEvento("OrdemRecusada", $"{name}: seguir bloqueado ({motivoBloqueioControle})");
            return false;
        }

        CancelarOrdemEspecial(false);
        PararRotaDeSeguimentoNaval("nova ordem de seguir");
        DefinirModoCombate(false);

        ComportamentoSeguirUniversal seguir = GetComponent<ComportamentoSeguirUniversal>();
        if (seguir == null)
        {
            seguir = gameObject.AddComponent<ComportamentoSeguirUniversal>();
        }

        seguir.Configurar(alvo, distanciaSeguimento);
        ordemControleAtual = OrdemControleUnidade.Seguindo;
        DiagnosticoDesempenhoJogo.IncrementarContadorMetrica("orders_emitted");
        return true;
    }

    private bool DestinoTerrestreBloqueadoPorDesmilitarizacao(Vector3 destino)
    {
        IdentidadeUnidade identidade = identidadeUnidade != null
            ? identidadeUnidade
            : SistemaDeDanos.ResolverIdentidade(this);
        bool unidadeTerrestre = identidade != null
                                && (identidade.tipoUnidade == TipoUnidade.Infantaria
                                    || identidade.tipoUnidade == TipoUnidade.Veiculo);
        return unidadeTerrestre
               && ContextoTerritorialDiplomatico.DestinoProibidoPorDesmilitarizacao(identidade.teamID, destino);
    }

    public void DefinirAlvoPrioritario(Transform alvo)
    {
        // Limpa o cache se for a primeira vez
        if (cacheCombateSujo) GarantirCacheCombate();

        foreach (var tiro in cacheSistemasDeTiro)
        {
            if (tiro != null) tiro.alvoPrioritario = alvo;
        }
        foreach (var torreta in cacheTorretas)
        {
            if (torreta != null) torreta.alvoPrioritario = alvo;
        }
        foreach (var modular in cacheTorretasModulares)
        {
            if (modular != null) modular.alvoPrioritario = alvo;
        }
        foreach (var lancador in cacheLancadoresNavais)
        {
            if (lancador != null) lancador.DefinirAlvoPrioritario(alvo);
        }

        SistemaArmamentoHelice armamentoHelice = GetComponent<SistemaArmamentoHelice>()
            ?? GetComponentInChildren<SistemaArmamentoHelice>(true);
        if (armamentoHelice != null) armamentoHelice.DefinirAlvoPrioritario(alvo);

        ControleDroneHasaf droneHasaf = GetComponent<ControleDroneHasaf>()
            ?? GetComponentInChildren<ControleDroneHasaf>(true);
        if (droneHasaf != null) droneHasaf.AtribuirAlvo(alvo);
        
        // Também avisa ao avião, inclusive quando o alvo é limpo. Sem a
        // segunda parte uma aeronave ficava presa em modo de ataque e a
        // rotina de patrulha nunca voltava a assumir o destino.
        if (controleAviao != null) controleAviao.alvoPrioritarioIA = alvo != null;
    }

    /// <summary>
    /// Retorna a prioridade explícita atualmente propagada aos sistemas de
    /// combate desta unidade. O cache é reutilizado para que consumidores como
    /// patrulhas não façam buscas globais a cada atualização.
    /// </summary>
    public Transform ObterAlvoPrioritarioAtual()
    {
        if (cacheCombateSujo) GarantirCacheCombate();

        for (int i = 0; i < cacheSistemasDeTiro.Length; i++)
        {
            SistemaDeTiro sistema = cacheSistemasDeTiro[i];
            if (sistema != null && sistema.alvoPrioritario != null)
                return sistema.alvoPrioritario;
        }

        for (int i = 0; i < cacheTorretas.Length; i++)
        {
            ControleTorreta torreta = cacheTorretas[i];
            if (torreta != null && torreta.alvoPrioritario != null)
                return torreta.alvoPrioritario;
        }

        for (int i = 0; i < cacheTorretasModulares.Length; i++)
        {
            ControleTorretaModular torreta = cacheTorretasModulares[i];
            if (torreta != null && torreta.alvoPrioritario != null)
                return torreta.alvoPrioritario;
        }

        for (int i = 0; i < cacheLancadoresNavais.Length; i++)
        {
            LancadorNaval lancador = cacheLancadoresNavais[i];
            if (lancador != null)
            {
                Transform alvo = lancador.ObterAlvoPrioritario();
                if (alvo != null) return alvo;
            }
        }

        return null;
    }

    public bool EmitirMissaoAereaOfensiva(Vector3 pontoAlvo, Transform alvoTransform)
    {
        Helicoptero helicopteroSemArmas = GetComponent<Helicoptero>();
        if (helicopteroSemArmas != null && !helicopteroSemArmas.podeAtacar)
            return false;
        AtualizarTrilhaOficial();
        AtualizarEstadoDeBloqueio();
        if (bloqueioControleAtivo)
        {
            DiagnosticoDesempenhoJogo.RegistrarEvento("OrdemRecusada", $"{name}: missao aerea ofensiva bloqueada ({motivoBloqueioControle})");
            return false;
        }

        bool ordemEmitida = EmitirOrdemMover(pontoAlvo, true);
        if (ordemEmitida)
        {
            // Só arma os subsistemas depois que o executor aceitou a ordem.
            // Assim falta de combustível, tripulação ou pista não deixa a
            // aeronave em combate sem uma missão efetivamente registrada.
            DefinirModoCombate(true);
            bool alvoEhAereo = alvoTransform != null
                && (alvoTransform.GetComponentInParent<ControleAviao>() != null
                    || alvoTransform.GetComponentInParent<ControleAviaoCaca>() != null
                    || alvoTransform.GetComponentInParent<Helicoptero>() != null
                    || alvoTransform.GetComponentInParent<C700TransporteAereo>() != null);

            if (lancadorMisselCaca != null)
            {
                lancadorMisselCaca.modoPassivo = false;
                lancadorMisselCaca.DefinirAlvoIA(alvoTransform, pontoAlvo, alvoTransform != null ? 15f : 20f);
            }

            // Limpa o alvo transform anterior antes de registrar o ataque.
            // Uma missão por coordenada também precisa manter a aeronave em
            // estado de alvo prioritário, mesmo sem um Transform associado.
            DefinirAlvoPrioritario(alvoTransform);

            if (aviaoBombardeiro != null)
            {
                aviaoBombardeiro.alvoAreaSolo = pontoAlvo;
                aviaoBombardeiro.alvoMassa1 = pontoAlvo + new Vector3(-35f, 0f, -10f);
                aviaoBombardeiro.alvoMassa2 = pontoAlvo + new Vector3(35f, 0f, 10f);
                aviaoBombardeiro.modoDeAtaque = alvoEhAereo
                    ? AviaoBombardeiro.ModoAtaque.Patrulha
                    : AviaoBombardeiro.ModoAtaque.AtaqueAoSolo;
            }

            if (controleAviao != null)
            {
                controleAviao.alvoEstrategico = pontoAlvo;
                controleAviao.centroDaPatrulha = pontoAlvo;
                if (alvoTransform != null || lancadorMisselCaca != null || aviaoBombardeiro != null)
                {
                    controleAviao.alvoPrioritarioIA = true;
                }
            }
        }
        return ordemEmitida;
    }

    public bool EmitirMissaoNavalOfensiva(Vector3 pontoAlvo, Transform alvoTransform, bool manterFormacao, bool cancelarComportamentos)
    {
        AtualizarTrilhaOficial();
        AtualizarEstadoDeBloqueio();
        if (bloqueioControleAtivo)
        {
            DiagnosticoDesempenhoJogo.RegistrarEvento("OrdemRecusada", $"{name}: missao naval ofensiva bloqueada ({motivoBloqueioControle})");
            return false;
        }

        if (controleNavioRealista != null && alvoTransform != null)
        {
            DefinirModoCombate(true);
            if (!controleNavioRealista.DefinirDestinoAtaqueLateral(alvoTransform.position))
            {
                DefinirModoCombate(false);
                return false;
            }
            if (lancadorMisselCaca != null)
            {
                lancadorMisselCaca.DefinirAlvoIA(alvoTransform, pontoAlvo, 6f);
            }
            DefinirAlvoPrioritario(alvoTransform);
            return true;
        }

        bool ordemEmitida = EmitirOrdemMover(pontoAlvo, cancelarComportamentos);
        if (ordemEmitida)
        {
            DefinirModoCombate(true);
            if (lancadorMisselCaca != null && alvoTransform != null)
            {
                lancadorMisselCaca.DefinirAlvoIA(alvoTransform, pontoAlvo, 6f);
            }
            DefinirAlvoPrioritario(alvoTransform);
        }
        return ordemEmitida;
    }

    public void CancelarOrdemEspecial()
    {
        bool pararRotaNaval = ordemControleAtual == OrdemControleUnidade.Seguindo
            || ordemControleAtual == OrdemControleUnidade.Patrulhando;
        CancelarOrdemEspecial(true);
        if (pararRotaNaval && EhUnidadeNaval()
            && !PararRotaDeSeguimentoNaval("ordem especial cancelada"))
        {
            EmitirOrdemParar();
        }
    }

    internal void LimparOrdensParaAncoragem()
    {
        CancelarOrdemEspecial(false);
        ordemControleAtual = OrdemControleUnidade.Parada;
        assinaturaPatrulhaAtual = string.Empty;
        proximoWatchdogOrdem = 0f;
        CancelarOrdemMovimentoExterna("ancoragem");
    }

    internal bool PararRotaDeSeguimentoNaval(string motivo)
    {
        if (controleNavioRealista != null)
        {
            controleNavioRealista.LimparNavegacao();
        }
        else if (controleSubmarino != null)
        {
            controleSubmarino.PararNavegacao();
        }
        else
        {
            return false;
        }

        CancelarOrdemMovimentoExterna(motivo);
        return true;
    }

    public EstadoControleUnidadeSnapshot ObterEstadoControle()
    {
        AtualizarTrilhaOficial();
        AtualizarEstadoDeBloqueio();
        return new EstadoControleUnidadeSnapshot
        {
            dominio = dominioControleAtual,
            ordemAtual = ordemControleAtual,
            modoCombateAtivo = modoCombateOficialAtivo,
            executorAtivo = executorControleAtual,
            bloqueada = bloqueioControleAtivo,
            motivoBloqueio = motivoBloqueioControle,
            possuiDestinoOrdenado = possuiDestinoOrdenado,
            ultimoDestino = ultimoDestinoOrdenado
        };
    }

    public string ObterOuCriarIdOrdemMovimento(string prefixo, Vector3 destino, TipoOrdemMovimento tipo)
    {
        if (controleOrdemMovimento != null
            && controleOrdemMovimento.PossuiOrdemAtiva
            && controleOrdemMovimento.Atual.Tipo == tipo
            && Vector3.Distance(controleOrdemMovimento.Atual.Destino, destino) <= 0.01f)
        {
            return controleOrdemMovimento.Atual.Id;
        }

        sequenciaOrdemMovimento++;
        string baseId = string.IsNullOrWhiteSpace(prefixo) ? "movimento" : prefixo.Trim();
        return baseId + ":" + GetInstanceID() + ":" + sequenciaOrdemMovimento;
    }

    private string ObterOuCriarIdOrdemPatrulha(string assinatura)
    {
        if (controleOrdemMovimento != null
            && controleOrdemMovimento.PossuiOrdemAtiva
            && controleOrdemMovimento.Atual.Tipo == TipoOrdemMovimento.Patrulha
            && string.Equals(assinaturaPatrulhaAtual, assinatura, System.StringComparison.Ordinal))
        {
            return controleOrdemMovimento.Atual.Id;
        }

        sequenciaOrdemMovimento++;
        return "patrulha:" + GetInstanceID() + ":" + sequenciaOrdemMovimento + ":" + assinatura;
    }

    private static string CalcularAssinaturaRota(IList<Vector3> rota)
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + (rota != null ? rota.Count : 0);
            if (rota != null)
            {
                for (int i = 0; i < rota.Count; i++)
                {
                    Vector3 ponto = rota[i];
                    hash = hash * 31 + Mathf.RoundToInt(ponto.x * 10f);
                    hash = hash * 31 + Mathf.RoundToInt(ponto.y * 10f);
                    hash = hash * 31 + Mathf.RoundToInt(ponto.z * 10f);
                }
            }

            return hash.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Registra uma ordem que será executada por um controlador especializado
    /// (por exemplo, ControleNavioRealista ou ControleSubmarino). O método não
    /// envia movimento: o executor continua sendo o único responsável por
    /// SetDestination, física naval ou rota aérea.
    /// </summary>
    public bool RegistrarOrdemMovimentoExterna(
        string id,
        string dono,
        Vector3 destino,
        TipoOrdemMovimento tipo,
        OrdemControleUnidade ordem = OrdemControleUnidade.Movendo)
    {
        if (controleOrdemMovimento == null)
        {
            controleOrdemMovimento = new ControleOrdemMovimentoRuntime(intervaloEntreTentativasOrdem);
            controleOrdemMovimento.EstadoAlterado += RegistrarMudancaDeEstadoDaOrdem;
        }

        string idFinal = string.IsNullOrWhiteSpace(id)
            ? ObterOuCriarIdOrdemMovimento("externa", destino, tipo)
            : id;
        bool foiIdempotente;
        if (!TentarPrepararOrdemMovimento(idFinal, dono, destino, tipo, out foiIdempotente))
        {
            return false;
        }

        if (!foiIdempotente)
        {
            RegistrarDestinoOrdenado(destino);
            ordemControleAtual = ordem;
            controleOrdemMovimento.ComecarMonitoramento(Time.unscaledTime);
        }
        return true;
    }

    public bool AtualizarOrdemMovimentoExterna(
        string id,
        string dono,
        Vector3 destino,
        TipoOrdemMovimento tipo)
    {
        if (controleOrdemMovimento == null
            || !controleOrdemMovimento.PossuiOrdemAtiva
            || controleOrdemMovimento.Atual == null
            || !string.Equals(controleOrdemMovimento.Atual.Id, id, System.StringComparison.Ordinal)
            || !string.Equals(controleOrdemMovimento.Atual.Dono, dono, System.StringComparison.Ordinal)
            || controleOrdemMovimento.Atual.Tipo != tipo)
        {
            return false;
        }

        if (!OrquestradorGlobalOrdens.AtualizarDestino(
                id,
                dono,
                gameObject,
                destino,
                tipo,
                Time.unscaledTime,
                out _))
        {
            return false;
        }

        if (!controleOrdemMovimento.AtualizarDestino(id, destino))
        {
            return false;
        }

        // Mantém o watchdog olhando para o alvo mais recente sem zerar o
        // tempo de falta de progresso. Assim uma perseguição móvel continua
        // protegida contra travamento real.
        ultimoDestinoOrdenado = destino;
        possuiDestinoOrdenado = true;
        return true;
    }

    public bool ConcluirOrdemMovimentoExterna(string motivo = "destino alcancado")
    {
        return ConcluirOrdemMovimento(motivo);
    }

    public bool FalharOrdemMovimentoExterna(string motivo)
    {
        if (controleOrdemMovimento == null)
        {
            return false;
        }

        bool falhou = controleOrdemMovimento.Falhar(motivo, Time.unscaledTime);
        if (falhou)
        {
            LimparDestinoOrdenado();
            LimparEstadoMovimentoAposFalha();
        }
        return falhou;
    }

    private bool TentarPrepararOrdemMovimento(
        string id,
        string dono,
        Vector3 destino,
        TipoOrdemMovimento tipo,
        out bool foiIdempotente)
    {
        foiIdempotente = false;
        string donoFinal = string.IsNullOrWhiteSpace(dono) ? nameof(ControleUnidade) : dono;
        float agora = Time.unscaledTime;
        if (!OrquestradorGlobalOrdens.TentarRegistrar(
                id,
                donoFinal,
                gameObject,
                destino,
                tipo,
                agora,
                out bool ordemGlobalIdempotente,
                out _))
        {
            return false;
        }

        if (ordemGlobalIdempotente)
        {
            if (OrquestradorGlobalOrdens.TentarObter(id, out OrquestradorGlobalOrdens.Registro registroGlobal)
                && registroGlobal.Terminada)
            {
                // O ID continua conhecido para impedir que uma ordem
                // concluida/falha/cancelada volte a chamar o executor fisico.
                foiIdempotente = true;
                return false;
            }

            foiIdempotente = true;
            return true;
        }

        if (controleOrdemMovimento == null)
        {
            controleOrdemMovimento = new ControleOrdemMovimentoRuntime(intervaloEntreTentativasOrdem);
            controleOrdemMovimento.EstadoAlterado += RegistrarMudancaDeEstadoDaOrdem;
        }

        if (!controleOrdemMovimento.TentarIniciar(
                id,
                donoFinal,
                gameObject,
                destino,
                tipo,
                agora,
                out bool ordemLocalIdempotente))
        {
            OrquestradorGlobalOrdens.LiberarUnidade(
                gameObject,
                "executor local recusou a ordem",
                agora);
            return false;
        }

        if (ordemLocalIdempotente)
        {
            foiIdempotente = true;
            OrquestradorGlobalOrdens.NotificarEstado(
                controleOrdemMovimento.Atual,
                controleOrdemMovimento.EstadoAtual,
                controleOrdemMovimento.EstadoAtual,
                agora);
            return true;
        }

        if (!controleOrdemMovimento.TentarIniciarTentativa(agora))
        {
            controleOrdemMovimento.Falhar("nao foi possivel iniciar a tentativa", agora);
            return false;
        }

        return true;
    }

    private TipoOrdemMovimento InferirTipoOrdemMovimento()
    {
        if (ordemControleAtual == OrdemControleUnidade.Patrulhando)
        {
            return TipoOrdemMovimento.Patrulha;
        }

        if (dominioControleAtual == DominioControleUnidade.Aereo)
        {
            return TipoOrdemMovimento.Aerea;
        }

        if (dominioControleAtual == DominioControleUnidade.NavalSuperficie
            || dominioControleAtual == DominioControleUnidade.NavalSubmerso)
        {
            return TipoOrdemMovimento.Naval;
        }

        return TipoOrdemMovimento.Terrestre;
    }

    private bool ConcluirOrdemMovimento(string motivo)
    {
        bool concluiu = controleOrdemMovimento != null
            && controleOrdemMovimento.Concluir(Time.unscaledTime);
        LimparDestinoOrdenado();
        if (ordemControleAtual == OrdemControleUnidade.Movendo
            || ordemControleAtual == OrdemControleUnidade.Recuando)
        {
            ordemControleAtual = OrdemControleUnidade.Ociosa;
        }
        return concluiu;
    }

    private void LimparEstadoMovimentoAposFalha()
    {
        if (ordemControleAtual == OrdemControleUnidade.Movendo
            || ordemControleAtual == OrdemControleUnidade.Recuando)
        {
            ordemControleAtual = OrdemControleUnidade.Ociosa;
        }
    }

    private void CancelarOrdemMovimentoExterna(string motivo)
    {
        if (controleOrdemMovimento != null)
        {
            controleOrdemMovimento.Cancelar(motivo, Time.unscaledTime);
        }
        LimparDestinoOrdenado();
    }

    private void RegistrarMudancaDeEstadoDaOrdem(
        OrdemMovimento ordem,
        EstadoOrdemMovimento anterior,
        EstadoOrdemMovimento novoEstado)
    {
        if (ordem == null || !DiagnosticoDesempenhoJogo.CapturaAtiva)
        {
            if (ordem != null)
            {
                OrquestradorGlobalOrdens.NotificarEstado(
                    ordem,
                    anterior,
                    novoEstado,
                    Time.unscaledTime);
            }
            return;
        }

        OrquestradorGlobalOrdens.NotificarEstado(
            ordem,
            anterior,
            novoEstado,
            Time.unscaledTime);

        string prefixo = name + " id=" + ordem.Id + " dono=" + ordem.Dono;
        if (novoEstado == EstadoOrdemMovimento.Falhou)
        {
            DiagnosticoDesempenhoJogo.RegistrarEvento(
                "OrdemFalhou",
                prefixo + " tentativas=" + ordem.Tentativas + " motivo=" + ordem.MotivoFalhaOuCancelamento);
            return;
        }

        if (novoEstado == EstadoOrdemMovimento.Concluida && ordem.Tentativas > 1)
        {
            DiagnosticoDesempenhoJogo.RegistrarEvento(
                "RecuperacaoMovimento",
                prefixo + " recuperada com sucesso apos tentativa=" + ordem.Tentativas);
            return;
        }

        DiagnosticoDesempenhoJogo.RegistrarEvento(
            "OrdemEstado",
            prefixo + " " + anterior + " -> " + novoEstado);
    }

    private bool ExecutarMoverParaPonto(Vector3 destino, bool cancelarComportamentos = true)
    {
        if (!CombustivelUnidade.PodeOperarObjeto(gameObject))
        {
            DefinirMotivoRecusaOrdem("sem combustível operacional");
            CombustivelUnidade combustivel = GetComponent<CombustivelUnidade>();
            if (combustivel != null)
            {
                combustivel.PararPorFaltaDeCombustivel();
            }
            return false;
        }

        // --- BLOQUEIO DE ÁGUA PARA UNIDADES TERRESTRES ---
        // Verifica se o destino é água e se a unidade tem permissão para entrar
        if (RegistroSuperficieMapa.TryClassify(destino, out ClassificacaoSuperficieMapa classe, out _))
        {
            bool ehTerrestre = !EhUnidadeNaval() && !ehAereo && hovercraftTransporte == null && c700TransporteAereo == null;
            if (ehTerrestre && classe == ClassificacaoSuperficieMapa.Agua)
            {
                // Debug.Log($"[Bloqueio] {name} recusou mover para Água profunda.");
                DefinirMotivoRecusaOrdem("destino na água, incompatível com unidade terrestre");
                return false;
            }
        }

        // Navios e submarinos só recebem destinos confirmados na água.
        // Isso evita que uma amostragem genérica do NavMesh escolha a layer Chao.
        if (EhUnidadeNaval() && !NavalPlacementResolver.IsWaterAtPosition(destino))
        {
            DefinirMotivoRecusaOrdem("destino fora da água navegável");
            Debug.LogWarning($"[ControleUnidade] {name}: destino naval recusado porque está fora da água ({destino.x:F0}, {destino.z:F0}).", this);
            return false;
        }

        RegistrarDestinoOrdenado(destino);

        if (c700TransporteAereo != null && c700TransporteAereo.EstaNoSolo && !c700TransporteAereo.AguardandoDestinoAereo)
        {
            c700TransporteAereo.ReceberOrdemMover(destino);
            return true;
        }

        if (cancelarComportamentos)
        {
            CancelarOrdemEspecial(false);
        }

        // Debug.Log($"[ControleUnidade] {name} recebeu MoverParaPonto({destino})...");

        // Avião de Passageiros / Cargueiro (Sistema de Aeroporto)
        if (c700TransporteAereo != null)
        {
            c700TransporteAereo.ReceberOrdemMover(destino);
            return true;
        }

        // O controlador moderno é a autoridade principal. Alguns prefabs
        // antigos ainda carregam ControleAviaoCaca junto dele; enviar a ordem
        // primeiro ao script antigo fazia o menu parecer sem resposta, pois
        // esse script desliga o próprio movimento quando encontra o moderno.
        if (controleAviao != null)
        {
            // Uma única porta de entrada mantém a coroutine de voo atual
            // sincronizada com a nova ordem. Alterar apenas alvoGPSVoo aqui
            // permitia que uma patrulha antiga sobrescrevesse o destino.
            bool aceita = controleAviao.ReceberOrdemManual(destino);
            if (!aceita)
            {
                DefinirMotivoRecusaOrdem(controleAviao.UltimoMotivoRecusaOrdem);
            }
            return aceita;
        }

        // Compatibilidade somente para prefabs que ainda não têm ControleAviao.
        if (controleAviaoCaca != null)
        {
            controleAviaoCaca.DefinirDestino(destino);
            return true;
        }

        if (helicopteroExterno != null)
        {
            helicopteroExterno.CancelarMissaoAeroporto();
            helicopteroExterno.Decolar(destino);
            return true;
        }

        if (ehAereo)
        {
            destinoAereo = destino;
            voando = true;
            return true;
        }

        if (hovercraftTransporte != null)
        {
            hovercraftTransporte.DefinirDestino(destino);

            if (agente != null && agente.enabled)
            {
                if (agente.isOnNavMesh) agente.ResetPath();
                agente.isStopped = true;
            }

            return true;
        }

        if (controleNavioRealista != null)
        {
            string ordemExternaId = controleOrdemMovimento != null
                && controleOrdemMovimento.PossuiOrdemAtiva
                && controleOrdemMovimento.Atual != null
                ? controleOrdemMovimento.Atual.Id
                : null;
            bool aceita = controleNavioRealista.DefinirDestino(destino, ordemExternaId);
            if (!aceita)
            {
                DefinirMotivoRecusaOrdem(controleNavioRealista.UltimoMotivoRecusaDestino);
            }
            return aceita;
        }

        if (controleSubmarino != null)
        {
            string ordemExternaId = controleOrdemMovimento != null
                && controleOrdemMovimento.PossuiOrdemAtiva
                && controleOrdemMovimento.Atual != null
                ? controleOrdemMovimento.Atual.Id
                : null;
            bool aceita = controleSubmarino.DefinirDestino(destino, ordemExternaId);
            if (!aceita)
            {
                DefinirMotivoRecusaOrdem(controleSubmarino.UltimoMotivoRecusaDestino);
            }
            return aceita;
        }

        // Segurança: Se o agente não foi pego no Awake (ex: adicionado depois), pega agora.
        if (agente == null) agente = GetComponent<NavMeshAgent>();

        if (agente != null)
        {
            if (agente.isOnNavMesh && agente.isActiveAndEnabled)
            {
                // ✨ SISTEMA DE NAVEGAÇÃO NAVAL REALISTA OU INTELIGENTE ✨
                if (controleNavioRealista != null)
                {
                    controleNavioRealista.DefinirDestino(destino);
                    // Debug.Log($"[Navegação] {name} usando Física Realista.");
                    return true;
                }

                // Verifica se é Submarino
                if (controleSubmarino != null)
                {
                    controleSubmarino.DefinirDestino(destino);
                    return true;
                }

                if (hovercraftTransporte != null)
                {
                    hovercraftTransporte.DefinirDestino(destino);
                    return true;
                }

                // Navegação normal (terrestre ou navio sem o sistema inteligente)
                AplicarDestinoNavMeshComCooldown(destino, false);
            }
            else
            {
                 // Agente fora do navmesh ou desativado - TENTA RECUPERAR!
                  if (!gameObject.activeInHierarchy)
                  {
                      DefinirMotivoRecusaOrdem("unidade inativa; não pode receber movimento");
                      return false; // Impede erros se o objeto estiver desligado (ex: em construção)
                  }
                 
                 try 
                 {
                     int areaMaskRecuperacao = agente.areaMask != 0
                         ? agente.areaMask
                         : (EhUnidadeNaval() ? (1 << 3) : NavMesh.AllAreas);
                     Vector3 origemBusca = transform.position;
                     if (!EhUnidadeNaval() && GlobalTerrainStreamer.Instance != null
                         && GlobalTerrainStreamer.Instance.TrySampleLandHeight(origemBusca, out float alturaTerrenoLocal))
                     {
                         origemBusca.y = alturaTerrenoLocal;
                     }

                     NavMeshHit hit;
                     bool pontoNavMeshValido = NavMesh.SamplePosition(origemBusca, out hit, 100f, areaMaskRecuperacao);

                     // Nunca habilita o agente fora da malha. Isso elimina o
                     // aviso "not close enough to the NavMesh" sem alterar o
                     // caminho normal das unidades já posicionadas na malha.
                     if (!agente.enabled)
                     {
                         if (!pontoNavMeshValido)
                         {
                             DefinirMotivoRecusaOrdem("unidade fora de uma NavMesh válida");
                             return false;
                         }
                         agente.enabled = true;
                     }

                     if (!agente.isOnNavMesh && pontoNavMeshValido)
                     {
                         agente.Warp(hit.position);
                     }

                     // Só dá a ordem se a recuperação funcionou
                     if (agente.isOnNavMesh && agente.isActiveAndEnabled)
                     {
                          if (controleNavioRealista != null)
                          {
                               string ordemExternaId = controleOrdemMovimento != null
                                   && controleOrdemMovimento.PossuiOrdemAtiva
                                   && controleOrdemMovimento.Atual != null
                                   ? controleOrdemMovimento.Atual.Id
                                   : null;
                               return controleNavioRealista.DefinirDestino(destino, ordemExternaId);
                          }

                         if (controleSubmarino != null)
                         {
                              string ordemExternaId = controleOrdemMovimento != null
                                  && controleOrdemMovimento.PossuiOrdemAtiva
                                  && controleOrdemMovimento.Atual != null
                                  ? controleOrdemMovimento.Atual.Id
                                  : null;
                              return controleSubmarino.DefinirDestino(destino, ordemExternaId);
                         }

                         AplicarDestinoNavMeshComCooldown(destino, true);
                     }
                 }
                  catch (System.Exception ex)
                  {
                      DefinirMotivoRecusaOrdem("falha ao recuperar a navegação: " + ex.Message);
                      Debug.LogWarning($"[ControleUnidade] Falha ao recuperar NavMeshAgent para {name}: {ex.Message}");
                      return false;
                  }
            }
        }

        bool possuiNavegacaoAtiva = agente != null && agente.enabled && agente.isOnNavMesh;
        if (!possuiNavegacaoAtiva)
        {
            DefinirMotivoRecusaOrdem("unidade sem executor de movimento ativo ou fora da NavMesh");
        }
        return possuiNavegacaoAtiva;
    }

    private bool PossuiAutonomiaTerrestreParaDestino(Vector3 destino)
    {
        if (ehAereo
            || EhUnidadeNaval()
            || controleAviao != null
            || controleAviaoCaca != null
            || helicopteroExterno != null
            || c700TransporteAereo != null
            || hovercraftTransporte != null
            || controleNavioRealista != null
            || controleSubmarino != null)
        {
            return true;
        }

        if (RegistroSuperficieMapa.TryClassify(destino, out ClassificacaoSuperficieMapa superficie, out _)
            && superficie == ClassificacaoSuperficieMapa.Agua)
        {
            return true;
        }

        CombustivelUnidade combustivel = GetComponent<CombustivelUnidade>();
        if (combustivel == null
            || combustivel.combustivelInfinito
            || !combustivel.usaCombustivel
            || combustivel.Capacidade <= 0f)
        {
            return true;
        }

        if (agente == null)
        {
            agente = GetComponent<NavMeshAgent>();
        }

        // O caminho de recuperação existente continua responsável por agentes
        // desativados ou fora da malha; sem rota calculável aqui não se inventa
        // uma regra nova para esses casos.
        if (agente == null || !agente.isActiveAndEnabled || !agente.isOnNavMesh)
        {
            return true;
        }

        if (caminhoAutonomiaNavMesh == null)
        {
            caminhoAutonomiaNavMesh = new NavMeshPath();
        }

        float velocidade = Mathf.Max(1f, agente.speed);
        if (agente.CalculatePath(destino, caminhoAutonomiaNavMesh)
            && caminhoAutonomiaNavMesh.status == NavMeshPathStatus.PathComplete)
        {
            Vector3 origem = transform.position;
            Vector3[] cantos = caminhoAutonomiaNavMesh.corners;
            for (int i = 0; i < cantos.Length; i++)
            {
                cantos[i].y = origem.y;
            }

            bool possuiAutonomia = combustivel.PossuiAutonomiaParaRota(
                origem,
                cantos,
                velocidade);
            if (possuiAutonomia)
            {
                return true;
            }

            RegistrarRecusaPorAutonomiaTerrestre();
            return false;
        }

        // A distância em linha reta é um limite inferior da rota. Se nem esse
        // trecho cabe no tanque, a ordem certamente não pode ser concluída;
        // caso contrário, mantemos o tratamento atual de caminhos parciais.
        Vector3 deslocamentoMinimo = destino - transform.position;
        deslocamentoMinimo.y = 0f;
        float distanciaMinima = deslocamentoMinimo.magnitude;
        float consumoMinimo = combustivel.EstimarConsumoParaDistancia(distanciaMinima, velocidade);
        if (combustivel.CombustivelAtual + 0.01f >= consumoMinimo)
        {
            return true;
        }

        RegistrarRecusaPorAutonomiaTerrestre();
        return false;
    }

    private void RegistrarRecusaPorAutonomiaTerrestre()
    {
        Debug.LogWarning(
            $"[ControleUnidade] Ordem terrestre recusada para {name}: combustível insuficiente para concluir a rota NavMesh.",
            this);
        DiagnosticoDesempenhoJogo.RegistrarEvento(
            "OrdemRecusada",
            $"{name}: combustível insuficiente para autonomia da rota terrestre");
    }

    private void AtualizarEstadoOtimizacao()
    {
        bool engajada = possuiDestinoOrdenado
            || ordemControleAtual == OrdemControleUnidade.Movendo
            || ordemControleAtual == OrdemControleUnidade.Patrulhando
            || ordemControleAtual == OrdemControleUnidade.Seguindo
            || ordemControleAtual == OrdemControleUnidade.Recuando;

        bool heroica = ehAereo || EhUnidadeNaval();
        InfraPerformanceGameplay.AtualizarEstadoBase(estadoOtimizacao, transform, selecionado, engajada, heroica);
    }

    private void CachearDetalheVeicularDistante()
    {
        if (identidadeUnidade == null || identidadeUnidade.tipoUnidade != TipoUnidade.Veiculo)
        {
            return;
        }

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        var detalhes = new List<Renderer>(8);
        var estadosOriginais = new List<bool>(8);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || renderer is SkinnedMeshRenderer)
            {
                continue;
            }

            string nome = renderer.gameObject.name.ToLowerInvariant();
            bool rodaSecundaria = (nome.Contains("wheel") && !nome.Contains("wheelhouse"))
                || nome.Contains("roda");
            if (!rodaSecundaria)
            {
                continue;
            }

            detalhes.Add(renderer);
            estadosOriginais.Add(renderer.enabled);
        }

        renderersDetalheVeicularDistante = detalhes.ToArray();
        estadoOriginalDetalheVeicular = estadosOriginais.ToArray();
    }

    private void AtualizarDetalheVeicularDistante()
    {
        if (renderersDetalheVeicularDistante == null || renderersDetalheVeicularDistante.Length == 0)
        {
            return;
        }

        bool estaEmCombate = PossuiAlvoDeCombateAtivo();
        bool ocultarDetalhes = estadoOtimizacao.distante
            && !selecionado
            && !estaEmCombate;
        if (ocultarDetalhes == detalheVeicularDistanteAplicado)
        {
            return;
        }

        detalheVeicularDistanteAplicado = ocultarDetalhes;
        for (int i = 0; i < renderersDetalheVeicularDistante.Length; i++)
        {
            Renderer renderer = renderersDetalheVeicularDistante[i];
            if (renderer == null)
            {
                continue;
            }

            renderer.enabled = ocultarDetalhes ? false : estadoOriginalDetalheVeicular[i];
        }
    }

    private void RestaurarDetalheVeicularDistante()
    {
        if (!detalheVeicularDistanteAplicado || renderersDetalheVeicularDistante == null)
        {
            return;
        }

        for (int i = 0; i < renderersDetalheVeicularDistante.Length; i++)
        {
            Renderer renderer = renderersDetalheVeicularDistante[i];
            if (renderer != null)
            {
                renderer.enabled = estadoOriginalDetalheVeicular[i];
            }
        }

        detalheVeicularDistanteAplicado = false;
    }

    private bool DeveAdiarTickTaticoDistante()
    {
        if (selecionado
            || ehAereo
            || EhUnidadeNaval()
            || estadoOtimizacao.estaEngajada
            || !estadoOtimizacao.distante
            || PossuiAlvoDeCombateAtivo())
        {
            return false;
        }

        float intervalo = InfraPerformanceGameplay.ResolverIntervalo(
            0.08f,
            estadoOtimizacao,
            tickPesado: false,
            preservarResposta: true);
        return !InfraPerformanceGameplay.DeveExecutar(
            this,
            ref estadoOtimizacao.proximoTickLogica,
            intervalo);
    }

    private bool PossuiAlvoDeCombateAtivo()
    {
        if (cacheCombateSujo)
        {
            GarantirCacheCombate();
        }

        for (int i = 0; i < cacheSistemasDeTiro.Length; i++)
        {
            SistemaDeTiro sistema = cacheSistemasDeTiro[i];
            if (sistema == null)
            {
                continue;
            }

            Transform alvo = sistema.alvoAtual != null ? sistema.alvoAtual : sistema.alvoPrioritario;
            if (alvo != null && alvo.gameObject.activeInHierarchy)
            {
                return true;
            }
        }

        return false;
    }

    private void AplicarDestinoNavMeshComCooldown(Vector3 destino, bool forcar)
    {
        if (agente == null || !agente.enabled || !agente.isActiveAndEnabled || !agente.isOnNavMesh)
        {
            return;
        }

        if (!EhUnidadeNaval() && !ehAereo && hovercraftTransporte == null
            && RegistroSuperficieMapa.TryClassify(
                destino,
                out ClassificacaoSuperficieMapa superficieDestino,
                out float alturaDestino))
        {
            if (superficieDestino == ClassificacaoSuperficieMapa.Agua)
            {
                // Clicks in the water band at the coast must resolve to the
                // nearest reachable point on the land side of that shoreline.
                // Otherwise the agent follows a partial path on the submerged
                // shelf and appears to stop short of the visible coast.
                if (TentarProjetarDestinoCosteiroTerrestre(destino, out Vector3 destinoCosteiro))
                    destino = destinoCosteiro;
            }
            else if (superficieDestino == ClassificacaoSuperficieMapa.Chao
                || superficieDestino == ClassificacaoSuperficieMapa.Costa)
            {
                // Tactical-map orders arrive with y=0. Use the authoritative
                // terrain height before sampling so an overlapping seabed
                // polygon cannot win simply because it is vertically nearer.
                destino.y = alturaDestino;

                if (NavMesh.SamplePosition(destino, out NavMeshHit destinoNavMesh, RaioAjusteDestinoTerrestre, agente.areaMask)
                    && RegistroSuperficieMapa.TryClassify(
                        destinoNavMesh.position,
                        out ClassificacaoSuperficieMapa superficieAjustada,
                        out _)
                    && (superficieAjustada == ClassificacaoSuperficieMapa.Chao
                        || superficieAjustada == ClassificacaoSuperficieMapa.Costa))
                {
                    // Only snap a land order when the sampled polygon is
                    // reachable from this unit; do not send it onto another
                    // disconnected landmass.
                    if (caminhoAutonomiaNavMesh == null)
                        caminhoAutonomiaNavMesh = new NavMeshPath();

                    if (agente.CalculatePath(destinoNavMesh.position, caminhoAutonomiaNavMesh)
                        && caminhoAutonomiaNavMesh.status == NavMeshPathStatus.PathComplete)
                    {
                        destino = destinoNavMesh.position;
                    }
                }
            }
        }

        if (agente != null && agente.enabled && !agente.isOnNavMesh)
        {
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hitRecuperacao, 35f, NavMesh.AllAreas))
            {
                agente.Warp(hitRecuperacao.position);
            }
        }

        float cooldownBase = EhUnidadeNaval() ? 1.10f : 0.80f;
        float cooldown = InfraPerformanceGameplay.ResolverIntervalo(cooldownBase, estadoOtimizacao, true, true);
        float tolerancia = EhUnidadeNaval() ? 8f : 4.5f;
        if (!InfraPerformanceGameplay.DeveAplicarReplan(destino, ref ultimoDestinoReplanNavMesh, ref proximoReplanNavMesh, cooldown, tolerancia, forcar))
        {
            if (agente.isOnNavMesh)
            {
                agente.isStopped = false;
            }
            return;
        }

        long inicioPath = InfraPerformanceGameplay.MarcarInicioMedicao();
        agente.SetDestination(destino);
        if (agente.isOnNavMesh)
        {
            agente.isStopped = false;
        }
        InfraPerformanceGameplay.RegistrarTempoDecorrido(CategoriaBudgetGameplay.Pathfinding, inicioPath);
    }

    private bool TentarProjetarDestinoCosteiroTerrestre(Vector3 destinoAgua, out Vector3 destinoCosteiro)
    {
        destinoCosteiro = destinoAgua;
        if (agente == null || !agente.isOnNavMesh
            || !RegistroSuperficieMapa.TryClassify(
                transform.position,
                out ClassificacaoSuperficieMapa superficieOrigem,
                out _)
            || (superficieOrigem != ClassificacaoSuperficieMapa.Chao
                && superficieOrigem != ClassificacaoSuperficieMapa.Costa))
        {
            return false;
        }

        Vector3 origem = transform.position;
        origem.y = 0f;
        Vector3 deslocamento = destinoAgua - origem;
        deslocamento.y = 0f;
        float distancia = deslocamento.magnitude;
        if (distancia <= 1f || distancia > DistanciaMaximaAjusteCostaTerrestre)
            return false;

        int amostras = Mathf.Clamp(
            Mathf.CeilToInt(distancia / PassoBuscaCostaTerrestre),
            4,
            80);
        float limiteTerra = 0f;
        float limiteAgua = 1f;
        bool encontrouTransicaoCosta = false;

        // Walk from the unit toward the clicked point and find the first
        // land-to-water interval. The source texture is lower resolution than
        // the streamed Terrain, so this coarse scan is followed by bisection.
        for (int i = 1; i <= amostras; i++)
        {
            float t = i / (float)amostras;
            Vector3 amostra = origem + deslocamento * t;
            if (!RegistroSuperficieMapa.TryClassify(
                    amostra,
                    out ClassificacaoSuperficieMapa superficieAmostra,
                    out _))
            {
                return false;
            }

            if (superficieAmostra == ClassificacaoSuperficieMapa.Agua)
            {
                limiteAgua = t;
                encontrouTransicaoCosta = true;
                break;
            }

            if (superficieAmostra == ClassificacaoSuperficieMapa.Chao
                || superficieAmostra == ClassificacaoSuperficieMapa.Costa)
            {
                limiteTerra = t;
                continue;
            }

            return false;
        }

        if (!encontrouTransicaoCosta)
            return false;

        for (int i = 0; i < IteracoesRefinamentoCostaTerrestre; i++)
        {
            float meio = (limiteTerra + limiteAgua) * 0.5f;
            Vector3 amostra = origem + deslocamento * meio;
            if (!RegistroSuperficieMapa.TryClassify(
                    amostra,
                    out ClassificacaoSuperficieMapa superficieAmostra,
                    out _))
            {
                return false;
            }

            if (superficieAmostra == ClassificacaoSuperficieMapa.Chao
                || superficieAmostra == ClassificacaoSuperficieMapa.Costa)
            {
                limiteTerra = meio;
            }
            else
            {
                limiteAgua = meio;
            }
        }

        if (caminhoAutonomiaNavMesh == null)
            caminhoAutonomiaNavMesh = new NavMeshPath();

        float recuoBase = Mathf.Max(MargemInteriorCostaTerrestre, agente.radius * 2f + 4f);
        float raioNavMesh = Mathf.Max(35f, agente.radius * 4f);
        for (int tentativa = 0; tentativa < 8; tentativa++)
        {
            float recuo = recuoBase * (1f + tentativa * 0.8f);
            float tTerra = Mathf.Max(0f, limiteTerra - recuo / distancia);
            Vector3 candidato = origem + deslocamento * tTerra;
            if (!RegistroSuperficieMapa.TryClassify(
                    candidato,
                    out ClassificacaoSuperficieMapa superficieCandidata,
                    out float alturaCandidata)
                || (superficieCandidata != ClassificacaoSuperficieMapa.Chao
                    && superficieCandidata != ClassificacaoSuperficieMapa.Costa))
            {
                continue;
            }

            candidato.y = alturaCandidata;
            if (!NavMesh.SamplePosition(candidato, out NavMeshHit hit, raioNavMesh, agente.areaMask)
                || !RegistroSuperficieMapa.TryClassify(
                    hit.position,
                    out ClassificacaoSuperficieMapa superficieHit,
                    out _)
                || (superficieHit != ClassificacaoSuperficieMapa.Chao
                    && superficieHit != ClassificacaoSuperficieMapa.Costa))
            {
                continue;
            }

            if (!agente.CalculatePath(hit.position, caminhoAutonomiaNavMesh)
                || caminhoAutonomiaNavMesh.status != NavMeshPathStatus.PathComplete)
            {
                continue;
            }

            destinoCosteiro = hit.position;
            return true;
        }

        return false;
    }

    private void RecuperarMovimentoTerrestreSeNecessario()
    {
        if (!possuiDestinoOrdenado || ehAereo || EhUnidadeNaval() || hovercraftTransporte != null || controleOrdemMovimento == null)
        {
            return;
        }

        if (!CombustivelUnidade.PodeOperarObjeto(gameObject)
            || Time.unscaledTime < proximaRecuperacaoMovimento)
        {
            return;
        }

        float distancia = Vector3.Distance(transform.position, ultimoDestinoOrdenado);
        if (distancia <= 3f)
        {
            return;
        }

        proximaRecuperacaoMovimento = Time.unscaledTime + 1.25f;
        if (agente == null)
        {
            agente = GetComponent<NavMeshAgent>();
        }

        if (agente == null)
        {
            return;
        }

        if (!agente.enabled || !agente.isOnNavMesh)
        {
            if (!agente.enabled)
            {
                agente.enabled = true;
            }

            int mascaraRec = agente.areaMask != 0 ? agente.areaMask : NavMesh.AllAreas;
            if (!agente.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hitRec, 45f, mascaraRec))
            {
                agente.Warp(hitRec.position);
            }

            if (agente.enabled && agente.isOnNavMesh)
            {
                agente.isStopped = false;
                agente.SetDestination(ultimoDestinoOrdenado);
                return;
            }

            controleOrdemMovimento.Falhar("NavMeshAgent indisponivel para recuperacao terrestre", Time.unscaledTime);
            LimparDestinoOrdenado();
            return;
        }
    }

    public float ObterVelocidadeAtualReal()
    {
        if (controleSubmarino != null) return controleSubmarino.VelocidadeAtual;
        if (controleNavioRealista != null) return controleNavioRealista.VelocidadeAtual;
        if (controleAviaoCaca != null) return controleAviaoCaca.VelocidadeAtual;
        if (controleAviao != null) return controleAviao.VelocidadeVooAtual;
        if (c17Transporte != null) return c17Transporte.VelocidadeAtual;
        if (agente != null && agente.enabled) return agente.velocity.magnitude;
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null) return rb.linearVelocity.magnitude;
        if (ehAereo && voando) return velocidadeVoo * multiplicadorVelocidadeComandoHud;
        return 0f;
    }

    public bool EhUnidadeAerea()
    {
        return ehAereo
            || controleAviao != null
            || controleAviaoCaca != null
            || helicopteroExterno != null
            || c700TransporteAereo != null
            || c17Transporte != null;
    }

    public bool PossuiControleVelocidadeHud =>
        controleAviao != null
        || controleAviaoCaca != null
        || helicopteroExterno != null
        || movimentoRealTerrestre != null
        || navioPetroleiro != null
        || controleNavioRealista != null
        || controleSubmarino != null
        || c700TransporteAereo != null
        || hovercraftTransporte != null
        || c17Transporte != null
        || ehAereo
        || (agente != null && agente.enabled);

    /// <summary>
    /// Ajusta em passos percentuais a velocidade de qualquer unidade móvel
    /// selecionada. Cada executor aplica o multiplicador ao próprio modelo de
    /// movimento; unidades paradas/estruturas não aceitam a ordem.
    /// </summary>
    public bool AjustarVelocidadeComandoHud(float variacao)
    {
        if (!PossuiControleVelocidadeHud) return false;

        float anterior = multiplicadorVelocidadeComandoHud;
        float novo = Mathf.Clamp(anterior + variacao, 0.5f, 2f);
        if (Mathf.Approximately(anterior, novo)) return false;
        multiplicadorVelocidadeComandoHud = novo;

        if (UsaNavMeshAgentGenerico())
        {
            if (velocidadeOriginalSalva < 0f)
                velocidadeOriginalSalva = Mathf.Max(0.1f, agente.speed / Mathf.Max(0.01f, anterior));
            float baseAtual = limiteVelocidadeAtivo && velocidadeAlvoLimiteSalva > 0f
                ? velocidadeAlvoLimiteSalva
                : velocidadeOriginalSalva;
            agente.speed = Mathf.Max(0.1f, baseAtual * novo);
        }
        return true;
    }

    private bool UsaNavMeshAgentGenerico()
    {
        return agente != null
            && agente.enabled
            && controleAviao == null
            && controleAviaoCaca == null
            && helicopteroExterno == null
            && movimentoRealTerrestre == null
            && navioPetroleiro == null
            && controleNavioRealista == null
            && controleSubmarino == null
            && c700TransporteAereo == null
            && hovercraftTransporte == null
            && c17Transporte == null
            && !ehAereo;
    }

    public bool EhUnidadeNaval()
    {
        return GetComponent<IdentidadeNaval>() != null ||
               controleNavioRealista != null ||
               controleSubmarino != null ||
               TryGetComponent<NavioPetroleiro>(out _) ||
               TryGetComponent<NavioTransporteTropas>(out _) ||
               TryGetComponent<GerenciadorPortaAvioes>(out _);
    }

    private bool EhNavioSuperficie()
    {
        return controleSubmarino == null && (
               GetComponent<IdentidadeNaval>() != null ||
               controleNavioRealista != null ||
               TryGetComponent<NavioPetroleiro>(out _) ||
               TryGetComponent<NavioTransporteTropas>(out _) ||
               TryGetComponent<GerenciadorPortaAvioes>(out _));
    }

    public bool DefinirModoCombate(bool ativo)
    {
        GarantirCacheCombate();
        AtualizarTrilhaOficial();

        bool alterouAlgo = false;
        modoCombateOficialAtivo = ativo;
        AtualizarAudioNavalSemControleDedicado();

        if (helicopteroExterno != null)
        {
            helicopteroExterno.AplicarModoCombateDoMenu(ativo);
            alterouAlgo = true;
        }

        if (lancadorMisselCaca != null)
        {
            lancadorMisselCaca.DefinirModoPassivoPeloMenu(!ativo);
            alterouAlgo = true;
        }

        for (int i = 0; i < cacheTorretas.Length; i++)
        {
            ControleTorreta torreta = cacheTorretas[i];
            if (torreta == null) continue;
            torreta.DefinirModoAtivo(ativo);
            alterouAlgo = true;
        }

        for (int i = 0; i < cacheTorretasModulares.Length; i++)
        {
            ControleTorretaModular torreta = cacheTorretasModulares[i];
            if (torreta == null) continue;
            torreta.DefinirModoAtivo(ativo);
            alterouAlgo = true;
        }

        for (int i = 0; i < cacheSistemasDeTiro.Length; i++)
        {
            SistemaDeTiro sistema = cacheSistemasDeTiro[i];
            if (sistema == null) continue;
            bool usarSomenteRadarMissil = lancadorMisselCaca != null;
            sistema.DefinirModoPassivo(usarSomenteRadarMissil || !ativo);
            alterouAlgo = true;
        }

        for (int i = 0; i < cacheNaviosRealistas.Length; i++)
        {
            ControleNavioRealista navio = cacheNaviosRealistas[i];
            if (navio == null) continue;
            navio.DefinirModoOperacao(
                ativo ? ControleNavioRealista.ModoOperacao.Ativo : ControleNavioRealista.ModoOperacao.Passivo,
                false);
            alterouAlgo = true;
        }

        for (int i = 0; i < cacheSistemasAntiMissil.Length; i++)
        {
            SistemaAntiMissil sistema = cacheSistemasAntiMissil[i];
            if (sistema == null) continue;
            sistema.DefinirModoAtivo(ativo);
            alterouAlgo = true;
        }

        for (int i = 0; i < cacheTorretasAntiaereas.Length; i++)
        {
            TorretaAntiaerea torreta = cacheTorretasAntiaereas[i];
            if (torreta == null) continue;
            torreta.DefinirModoAtivo(ativo);
            alterouAlgo = true;
        }

        for (int i = 0; i < cacheLancadoresNavais.Length; i++)
        {
            LancadorNaval lancador = cacheLancadoresNavais[i];
            if (lancador == null) continue;
            lancador.DefinirModoCombate(ativo);
            alterouAlgo = true;
        }

        for (int i = 0; i < cacheSubmarinos.Length; i++)
        {
            ControleSubmarino submarino = cacheSubmarinos[i];
            if (submarino == null) continue;
            submarino.DefinirModoOperacao(
                ativo ? ControleSubmarino.ModoOperacao.Automatico : ControleSubmarino.ModoOperacao.Passivo,
                false);
            alterouAlgo = true;
        }

        return alterouAlgo;
    }

    private void AtualizarAudioNavalSemControleDedicado()
    {
        if (!EhUnidadeNaval()
            || controleNavioRealista != null
            || controleSubmarino != null
            || navioPetroleiro != null)
        {
            return;
        }

        // Transportes anfíbios e navios legados sem controlador de motor
        // dedicado acompanham o estado operacional comum da unidade.
        AudioRuntime.DefinirAudioNaval(gameObject, modoCombateOficialAtivo);
    }

    /// <summary>
    /// Alterna o estado operacional pelo mesmo comando usado pela tecla I.
    /// Cada executor mantém o seu ciclo próprio; unidades sem ciclo específico
    /// usam o estado de combate ATIVO/PASSIVO já exibido no menu.
    /// </summary>
    public string AlternarEstadoOperacional()
    {
        // O navio de abastecimento usa o mesmo atalho I, mas seu ciclo é
        // logístico (manual/automático), não o ciclo de combate
        // ATIVO/PASSIVO do ControleNavioRealista.
        NavioAbastecimento abastecedor = GetComponent<NavioAbastecimento>()
            ?? GetComponentInParent<NavioAbastecimento>()
            ?? GetComponentInChildren<NavioAbastecimento>(true);
        if (abastecedor != null)
        {
            return abastecedor.AlternarModoOperacao();
        }

        CaminhaoTanqueAbastecimento caminhaoTerrestre = GetComponent<CaminhaoTanqueAbastecimento>()
            ?? GetComponentInParent<CaminhaoTanqueAbastecimento>()
            ?? GetComponentInChildren<CaminhaoTanqueAbastecimento>(true);
        if (caminhaoTerrestre != null)
        {
            return caminhaoTerrestre.AlternarModoOperacao();
        }

        if (EhUnidadeNaval())
        {
            return MenuCombateNaval.CiclarModoCombate(this);
        }

        if (controleNavioRealista != null)
        {
            ControleNavioRealista.ModoOperacao novoModo = controleNavioRealista.modoOperacao == ControleNavioRealista.ModoOperacao.Ativo
                ? ControleNavioRealista.ModoOperacao.Passivo
                : ControleNavioRealista.ModoOperacao.Ativo;
            controleNavioRealista.DefinirModoOperacao(novoModo);
            DefinirModoCombate(novoModo == ControleNavioRealista.ModoOperacao.Ativo);
            return novoModo.ToString().ToUpperInvariant();
        }

        if (TryObterEstadoCombate(out bool passivo, out _))
        {
            bool novoAtivo = passivo;
            DefinirModoCombate(novoAtivo);
            return novoAtivo ? "ATIVO" : "PASSIVO";
        }

        bool fallbackAtivo = !modoCombateOficialAtivo;
        DefinirModoCombate(fallbackAtivo);
        return fallbackAtivo ? "ATIVO" : "PASSIVO";
    }

    public bool TryObterEstadoCombate(out bool passivo, out string descricao)
    {
        GarantirCacheCombate();
        AtualizarTrilhaOficial();

        bool encontrou = false;
        bool estadoInicial = false;
        bool misto = false;

        RegistrarEstadoCombate(cacheTorretas, ref encontrou, ref estadoInicial, ref misto, delegate(ControleTorreta t) { return t != null && t.modoPassivo; });
        RegistrarEstadoCombate(cacheTorretasModulares, ref encontrou, ref estadoInicial, ref misto, delegate(ControleTorretaModular t) { return t != null && t.modoPassivo; });
        RegistrarEstadoCombate(cacheSistemasDeTiro, ref encontrou, ref estadoInicial, ref misto, delegate(SistemaDeTiro t) { return t != null && t.modoPassivo; });
        RegistrarEstadoCombateNavios(cacheNaviosRealistas, ref encontrou, ref estadoInicial, ref misto);
        RegistrarEstadoCombate(cacheSistemasAntiMissil, ref encontrou, ref estadoInicial, ref misto, delegate(SistemaAntiMissil s) { return s != null && s.modoPassivo; });
        RegistrarEstadoCombate(cacheTorretasAntiaereas, ref encontrou, ref estadoInicial, ref misto, delegate(TorretaAntiaerea t) { return t != null && t.modoPassivo; });
        RegistrarEstadoCombate(cacheLancadoresNavais, ref encontrou, ref estadoInicial, ref misto, delegate(LancadorNaval l) { return l != null && l.ModoPassivo; });

        if (!encontrou)
        {
            passivo = !modoCombateOficialAtivo;
            descricao = modoCombateOficialAtivo ? "ATIVO" : "PASSIVO";
            return true;
        }

        if (misto)
        {
            passivo = false;
            descricao = "MISTO";
            return true;
        }

        passivo = estadoInicial;
        modoCombateOficialAtivo = !passivo;
        descricao = passivo ? "PASSIVO" : "ATIVO";
        return true;
    }

    public void AplicarLimiteVelocidade(float velocidadeAlvo)
    {
        // Salva a original apenas na primeira vez
        if (velocidadeOriginalSalva < 0f)
        {
            if (TryGetComponent<ControleAviao>(out var aviao)) velocidadeOriginalSalva = aviao.velocidadeMaximaVoo;
            else if (TryGetComponent<ControleAviaoCaca>(out var caca)) velocidadeOriginalSalva = caca.velocidadeCruzeiro;
            else if (TryGetComponent<Helicoptero>(out var helicoptero)) velocidadeOriginalSalva = helicoptero.velocidadeNavegacao;
            else if (TryGetComponent<ControleNavioRealista>(out var nav1)) velocidadeOriginalSalva = nav1.velocidadeMaxima;
            else if (controleSubmarino != null) velocidadeOriginalSalva = controleSubmarino.VelocidadeMaxima;
            else if (TryGetComponent<NavMeshAgent>(out var nma)) velocidadeOriginalSalva = nma.speed / Mathf.Max(0.01f, multiplicadorVelocidadeComandoHud);
            else velocidadeOriginalSalva = 0f;
        }

        limiteVelocidadeAtivo = true;
        velocidadeAlvoLimiteSalva = Mathf.Max(0.1f, velocidadeAlvo);
        ModificarVelocidadeInterna(velocidadeAlvo);
    }

    public void RestaurarVelocidadeOriginal()
    {
        if (limiteVelocidadeAtivo && velocidadeOriginalSalva > 0f)
        {
            ModificarVelocidadeInterna(velocidadeOriginalSalva);
            limiteVelocidadeAtivo = false;
            velocidadeAlvoLimiteSalva = -1f;
        }
    }

    private void ModificarVelocidadeInterna(float v)
    {
        if (TryGetComponent<ControleAviao>(out var aviao)) aviao.velocidadeMaximaVoo = Mathf.Max(v, aviao.velocidadeSolo * 2.5f); // Avião não pode parar no ar
        else if (TryGetComponent<ControleAviaoCaca>(out var caca))
        {
            caca.velocidadeCruzeiro = Mathf.Max(v, caca.velocidadeTaxi * 2.5f);
            caca.velocidadeAtaque = Mathf.Max(caca.velocidadeCruzeiro, v * 1.4f);
        }
        else if (TryGetComponent<Helicoptero>(out var helicoptero)) helicoptero.velocidadeNavegacao = Mathf.Max(0.1f, v);
        else if (TryGetComponent<ControleNavioRealista>(out var nav1)) nav1.velocidadeMaxima = v;
        else if (controleSubmarino != null) controleSubmarino.DefinirVelocidadeMaxima(v);
        else if (TryGetComponent<NavMeshAgent>(out var nma)) { if(nma.enabled) nma.speed = Mathf.Max(0.1f, v * multiplicadorVelocidadeComandoHud); }
    }

    private void RegistrarEstadoCombateValor(bool valido, bool passivoAtual, ref bool encontrou, ref bool estadoInicial, ref bool misto)
    {
        if (!valido || misto)
        {
            return;
        }

        if (!encontrou)
        {
            estadoInicial = passivoAtual;
            encontrou = true;
            return;
        }

        if (estadoInicial != passivoAtual)
        {
            misto = true;
        }
    }

    private static void RegistrarEstadoCombate<T>(T[] componentes, ref bool encontrou, ref bool estadoInicial, ref bool misto, System.Func<T, bool> leitor)
    {
        if (componentes == null) return;

        for (int i = 0; i < componentes.Length; i++)
        {
            T componente = componentes[i];
            if (componente == null) continue;

            bool estado = leitor(componente);
            if (!encontrou)
            {
                encontrou = true;
                estadoInicial = estado;
            }
            else if (estado != estadoInicial)
            {
                misto = true;
            }
        }
    }

    private static void RegistrarEstadoCombateNavios(ControleNavioRealista[] navios, ref bool encontrou, ref bool estadoInicial, ref bool misto)
    {
        if (navios == null) return;

        for (int i = 0; i < navios.Length; i++)
        {
            ControleNavioRealista navio = navios[i];
            if (navio == null) continue;

            bool passivoAtual = navio.modoOperacao == ControleNavioRealista.ModoOperacao.Passivo;
            if (!encontrou)
            {
                encontrou = true;
                estadoInicial = passivoAtual;
            }
            else if (estadoInicial != passivoAtual)
            {
                misto = true;
            }
        }
    }

    private void GarantirCacheCombate()
    {
        if (!cacheCombateSujo)
        {
            return;
        }

        cacheTorretas = GetComponentsInChildren<ControleTorreta>(true);
        cacheTorretasModulares = GetComponentsInChildren<ControleTorretaModular>(true);
        cacheSistemasDeTiro = GetComponentsInChildren<SistemaDeTiro>(true);
        cacheNaviosRealistas = GetComponentsInChildren<ControleNavioRealista>(true);
        cacheSistemasAntiMissil = GetComponentsInChildren<SistemaAntiMissil>(true);
        cacheTorretasAntiaereas = GetComponentsInChildren<TorretaAntiaerea>(true);
        cacheLancadoresNavais = GetComponentsInChildren<LancadorNaval>(true);
        cacheSubmarinos = GetComponentsInChildren<ControleSubmarino>(true);
        cacheAvioesAC130 = GetComponentsInChildren<ControleAviaoAC130>(true);
        cacheCombateSujo = false;
    }

    /// <summary>Maior alcance efetivo de arma desta unidade, usando os caches de combate existentes.</summary>
    public float ObterAlcanceAtaqueMaximo()
    {
        if (cacheCombateSujo) GarantirCacheCombate();
        float alcanceMaximo = 0f;

        for (int i = 0; i < cacheSistemasDeTiro.Length; i++)
            if (cacheSistemasDeTiro[i] != null) alcanceMaximo = Mathf.Max(alcanceMaximo, cacheSistemasDeTiro[i].alcanceTiro);
        for (int i = 0; i < cacheTorretas.Length; i++)
            if (cacheTorretas[i] != null) alcanceMaximo = Mathf.Max(alcanceMaximo, cacheTorretas[i].alcance);
        for (int i = 0; i < cacheTorretasModulares.Length; i++)
        {
            ControleTorretaModular torreta = cacheTorretasModulares[i];
            if (torreta == null) continue;
            if (torreta.armas == null || torreta.armas.Count == 0) continue;
            float alcanceTorreta = 0f;
            for (int arma = 0; arma < torreta.armas.Count; arma++)
                if (torreta.armas[arma] != null) alcanceTorreta = Mathf.Max(alcanceTorreta, torreta.armas[arma].alcanceMaximo);
            alcanceMaximo = Mathf.Max(alcanceMaximo, alcanceTorreta > 0f ? alcanceTorreta : torreta.alcanceRadar);
        }
        for (int i = 0; i < cacheTorretasAntiaereas.Length; i++)
            if (cacheTorretasAntiaereas[i] != null) alcanceMaximo = Mathf.Max(alcanceMaximo, cacheTorretasAntiaereas[i].alcanceArea);
        for (int i = 0; i < cacheSubmarinos.Length; i++)
            if (cacheSubmarinos[i] != null) alcanceMaximo = Mathf.Max(alcanceMaximo, cacheSubmarinos[i].alcanceTorpedos, cacheSubmarinos[i].alcanceMisseis);
        for (int i = 0; i < cacheNaviosRealistas.Length; i++)
            if (cacheNaviosRealistas[i] != null && cacheNaviosRealistas[i].possuiTorpedos) alcanceMaximo = Mathf.Max(alcanceMaximo, cacheNaviosRealistas[i].alcanceTorpedos);
        for (int i = 0; i < cacheAvioesAC130.Length; i++)
            if (cacheAvioesAC130[i] != null) alcanceMaximo = Mathf.Max(alcanceMaximo, cacheAvioesAC130[i].alcanceArmasAC130);

        return Mathf.Max(0f, alcanceMaximo);
    }

    [Header("Visual de Alcance")]
    public LineRenderer linhaAlcance;
    public Color corAlcance = new Color(1f, 0f, 0f, 0.8f); // Vermelho
    public float larguraLinha = 0.15f;
    public int segmentosCirculo = 50;

    void CriarVisualAlcance()
    {
        if (linhaAlcance != null) return;

        // Tenta pegar o alcance da Torreta ou Sistema de Tiro
        float alcance = 0f;
        var torreta = GetComponent<ControleTorreta>();
        if (torreta != null) alcance = torreta.alcance;
        else 
        {
            var tiro = GetComponent<SistemaDeTiro>();
            if (tiro != null) alcance = tiro.alcanceTiro;
        }

        // Se não tem alcance de tiro, não desenha nada
        if (alcance <= 0) return;

        // Cria o LineRenderer
        GameObject objLinha = new GameObject("LinhaAlcance");
        objLinha.transform.SetParent(this.transform);
        objLinha.transform.localPosition = Vector3.zero;
        
        linhaAlcance = objLinha.AddComponent<LineRenderer>();
        linhaAlcance.useWorldSpace = false; // Relativo ao pai (se mover, move junto)
        linhaAlcance.startWidth = larguraLinha;
        linhaAlcance.endWidth = larguraLinha;
        linhaAlcance.positionCount = segmentosCirculo + 1;
        linhaAlcance.loop = true;
        
        // Material simples (unlit) compartilhado para não inflar instâncias
        linhaAlcance.sharedMaterial = ObterMatSpritesDefault();
        linhaAlcance.startColor = corAlcance;
        linhaAlcance.endColor = corAlcance;

        // Desenha o círculo
        float angulo = 0f;
        for (int i = 0; i < segmentosCirculo + 1; i++)
        {
            float x = Mathf.Sin(Mathf.Deg2Rad * angulo) * alcance;
            float z = Mathf.Cos(Mathf.Deg2Rad * angulo) * alcance;
            
            linhaAlcance.SetPosition(i, new Vector3(x, 0.5f, z)); // 0.5f de altura do chão
            
            angulo += (360f / segmentosCirculo);
        }
        
        linhaAlcance.gameObject.SetActive(false); // Começa invisível
    }

    [Header("Visual de Caminho")]
    public LineRenderer linhaCaminho;
    public Color corCaminho = new Color(0f, 1f, 0.5f, 0.4f);

    void CriarVisualCaminho()
    {
        if (linhaCaminho != null) return;
        
        GameObject objLinha = new GameObject("LinhaCaminho");
        objLinha.transform.SetParent(this.transform);
        objLinha.transform.localPosition = Vector3.zero;
        
        linhaCaminho = objLinha.AddComponent<LineRenderer>();
        linhaCaminho.useWorldSpace = true;
        linhaCaminho.startWidth = 0.5f;
        linhaCaminho.endWidth = 0.5f;
        // CORREÇÃO: começa com 0 pontos para não renderizar lixo antes de ser atualizado
        linhaCaminho.positionCount = 0;
        
        linhaCaminho.sharedMaterial = ObterMatSpritesDefault();
        linhaCaminho.startColor = corCaminho;
        linhaCaminho.endColor = corCaminho;
        linhaCaminho.gameObject.SetActive(false);
        linhaCaminho.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void AtualizarVisualCaminho()
    {
        // Garante que a linha de caminho esteja sempre desativada e sem pontos
        if (linhaCaminho != null)
        {
            if (linhaCaminho.positionCount > 0)
                linhaCaminho.positionCount = 0;
            if (linhaCaminho.gameObject.activeSelf)
                linhaCaminho.gameObject.SetActive(false);
        }
        return;
#if false
        // Desenho da linha verde desativado conforme solicitado
        if (!selecionado || linhaCaminho == null) return;

        Vector3 metaLinha = Vector3.zero;
        bool tentarDesenharReta = false;

        // Tenta Aéreo Genérico
        if (ehAereo && voando)
        {
            metaLinha = destinoAereo;
            tentarDesenharReta = true;
        }
        else if (helicopteroExterno != null)
        {
            metaLinha = helicopteroExterno.destino; 
            if (helicopteroExterno.estaVoando && Vector3.Distance(transform.position, metaLinha) > 2f) 
                tentarDesenharReta = true;
        }

        if (c700TransporteAereo != null && c700TransporteAereo.TemDestinoVisual)
        {
            metaLinha = c700TransporteAereo.DestinoVisualAtual;
            if (Vector3.Distance(transform.position, metaLinha) > 2f)
            {
                tentarDesenharReta = true;
            }
        }

        ControleAviao aviao = GetComponent<ControleAviao>();
        if (aviao != null)
        {
            if (aviao.estaEmModoVooFisico || aviao.estadoAtual == ControleAviao.EstadoAviao.Pousando || aviao.estadoAtual == ControleAviao.EstadoAviao.EmMissao)
            {
                metaLinha = aviao.alvoGPSVoo;
                if (Vector3.Distance(transform.position, metaLinha) > 2f && metaLinha != Vector3.zero) 
                    tentarDesenharReta = true;
            }
        }

        // Tenta ControleAviaoCaca (Caça Militar)
        ControleAviaoCaca caca = GetComponent<ControleAviaoCaca>();
        if (caca != null)
        {
            metaLinha = caca.DestinoAtual;
            if (Vector3.Distance(transform.position, metaLinha) > 2f)
                tentarDesenharReta = true;
        }

        if (tentarDesenharReta)
        {
            linhaCaminho.positionCount = 2;
            linhaCaminho.SetPosition(0, transform.position + Vector3.up * 1f);
            linhaCaminho.SetPosition(1, metaLinha + Vector3.up * 1f);
            if (!linhaCaminho.gameObject.activeSelf) linhaCaminho.gameObject.SetActive(true);
        }
        else if (agente != null && agente.enabled && agente.hasPath)
        {
            var caminho = agente.path;
            linhaCaminho.positionCount = caminho.corners.Length;
            for(int i = 0; i < caminho.corners.Length; i++)
            {
                linhaCaminho.SetPosition(i, caminho.corners[i] + Vector3.up * 0.5f);
            }
            if (!linhaCaminho.gameObject.activeSelf) linhaCaminho.gameObject.SetActive(true);
        }
        else if (TentarDesenharLinhaFallback())
        {
            if (!linhaCaminho.gameObject.activeSelf) linhaCaminho.gameObject.SetActive(true);
        }
        else
        {
            if (linhaCaminho.gameObject.activeSelf) linhaCaminho.gameObject.SetActive(false);
        }
#endif
    }

    void RegistrarDestinoOrdenado(Vector3 destino)
    {
        ultimoDestinoOrdenado = destino;
        possuiDestinoOrdenado = true;
        tempoSemProgressoOrdem = 0f;
        reemissoesWatchdogOrdem = 0;
        posicaoWatchdogAnterior = transform.position;
    }

    private void AtualizarWatchdogOrdem()
    {
        if (!Application.isPlaying || !possuiDestinoOrdenado || controleOrdemMovimento == null)
        {
            posicaoWatchdogAnterior = transform.position;
            tempoSemProgressoOrdem = 0f;
            reemissoesWatchdogOrdem = 0;
            return;
        }

        if (Time.unscaledTime < proximoWatchdogOrdem)
        {
            return;
        }

        proximoWatchdogOrdem = Time.unscaledTime + IntervaloWatchdogOrdem;
        float distanciaMovida = Vector3.Distance(
            new Vector3(transform.position.x, 0f, transform.position.z),
            new Vector3(posicaoWatchdogAnterior.x, 0f, posicaoWatchdogAnterior.z));
        float distanciaAnteriorAoDestino = Vector3.Distance(posicaoWatchdogAnterior, ultimoDestinoOrdenado);
        float distanciaAtualAoDestino = Vector3.Distance(transform.position, ultimoDestinoOrdenado);
        posicaoWatchdogAnterior = transform.position;

        AtualizarEstadoDeBloqueio();
        if (distanciaMovida > 0.45f || ordemControleAtual == OrdemControleUnidade.Parada)
        {
            tempoSemProgressoOrdem = 0f;
            reemissoesWatchdogOrdem = 0;
            controleOrdemMovimento.RegistrarProgresso(Time.unscaledTime);
            return;
        }

        // Aproximação também é progresso, mesmo quando a unidade gira ou usa
        // um executor que não expõe velocidade diretamente.
        if (distanciaAtualAoDestino + 0.45f < distanciaAnteriorAoDestino)
        {
            tempoSemProgressoOrdem = 0f;
            controleOrdemMovimento.RegistrarProgresso(Time.unscaledTime);
            return;
        }

        if (controleOrdemMovimento.EstadoAtual == EstadoOrdemMovimento.EsperandoNovaTentativa)
        {
            if (controleOrdemMovimento.PodeTentarNovamente(Time.unscaledTime))
            {
                ExecutarNovaTentativaOrdem();
            }
            return;
        }

        if (bloqueioControleAtivo && !PodeMoverSemTripulacao())
        {
            string motivoBloqueio = string.IsNullOrEmpty(motivoBloqueioControle)
                ? "Bloqueio de controle ativo"
                : motivoBloqueioControle;
            if (controleOrdemMovimento.AgendarNovaTentativa(Time.unscaledTime, motivoBloqueio))
            {
                tempoSemProgressoOrdem = 0f;
            }
            else
            {
                controleOrdemMovimento.Falhar(motivoBloqueio, Time.unscaledTime);
                LimparDestinoOrdenado();
                LimparEstadoMovimentoAposFalha();
            }
            return;
        }

        if (controleOrdemMovimento.EstadoAtual == EstadoOrdemMovimento.Recalculando)
        {
            string motivoRecalculo = string.IsNullOrEmpty(controleOrdemMovimento.Atual.MotivoFalhaOuCancelamento)
                ? "recalculo sem rota valida"
                : controleOrdemMovimento.Atual.MotivoFalhaOuCancelamento;
            controleOrdemMovimento.Falhar("tentativas esgotadas: " + motivoRecalculo, Time.unscaledTime);
            LimparDestinoOrdenado();
            LimparEstadoMovimentoAposFalha();
            return;
        }

        tempoSemProgressoOrdem += IntervaloWatchdogOrdem;
        if (tempoSemProgressoOrdem < TempoMaximoSemProgresso)
        {
            return;
        }

        string causa = DiagnosticarCausaOrdemTravada();
        tempoSemProgressoOrdem = 0f;
        reemissoesWatchdogOrdem++;
        if (controleOrdemMovimento.AgendarNovaTentativa(Time.unscaledTime, causa))
        {
            return;
        }

        controleOrdemMovimento.Falhar("tentativas esgotadas: " + causa, Time.unscaledTime);
        LimparDestinoOrdenado();
        LimparEstadoMovimentoAposFalha();
    }

    private void ExecutarNovaTentativaOrdem()
    {
        if (controleOrdemMovimento == null || !controleOrdemMovimento.PrepararRecalculo(Time.unscaledTime))
        {
            return;
        }

        AtualizarEstadoDeBloqueio();
        if (bloqueioControleAtivo && !PodeMoverSemTripulacao())
        {
            controleOrdemMovimento.Falhar(
                string.IsNullOrEmpty(motivoBloqueioControle) ? "bloqueio durante recuperacao" : motivoBloqueioControle,
                Time.unscaledTime);
            LimparDestinoOrdenado();
            LimparEstadoMovimentoAposFalha();
            return;
        }

        if (!controleOrdemMovimento.TentarIniciarTentativa(Time.unscaledTime)
            || !PossuiAutonomiaTerrestreParaDestino(ultimoDestinoOrdenado)
            || !ExecutarMoverParaPonto(ultimoDestinoOrdenado, false))
        {
            controleOrdemMovimento.Falhar("recuperacao recusada pelo executor", Time.unscaledTime);
            LimparDestinoOrdenado();
            LimparEstadoMovimentoAposFalha();
            return;
        }

        controleOrdemMovimento.ComecarMonitoramento(Time.unscaledTime);
        tempoSemProgressoOrdem = 0f;
        posicaoWatchdogAnterior = transform.position;
    }

    private string DiagnosticarCausaOrdemTravada()
    {
        if (bloqueioControleAtivo && !string.IsNullOrWhiteSpace(motivoBloqueioControle))
        {
            return motivoBloqueioControle;
        }

        if (!CombustivelUnidade.PodeOperarObjeto(gameObject))
        {
            return "Sem combustivel";
        }

        if (helicopteroExterno != null && helicopteroExterno.EstaSobControleDoAeroporto())
        {
            return "Helicoptero sob controle do aeroporto";
        }

        if (agente != null)
        {
            if (!agente.enabled)
            {
                return "NavMeshAgent desativado";
            }

            if (!agente.isOnNavMesh)
            {
                return "NavMeshAgent fora do NavMesh";
            }

            if (agente.pathPending)
            {
                return "NavMeshAgent calculando caminho";
            }

            if (agente.pathStatus == NavMeshPathStatus.PathInvalid)
            {
                return "NavMeshAgent com caminho invalido";
            }

            if (agente.pathStatus == NavMeshPathStatus.PathPartial)
            {
                return "NavMeshAgent com caminho parcial";
            }

            if (agente.isStopped)
            {
                return "NavMeshAgent parado";
            }

            if (!agente.hasPath && Vector3.Distance(transform.position, ultimoDestinoOrdenado) > 2.5f)
            {
                return "NavMeshAgent sem caminho";
            }
        }

        if (controleNavioRealista != null)
        {
            return "Executor naval sem progresso";
        }

        if (controleSubmarino != null)
        {
            return "Executor submarino sem progresso";
        }

        if (controleAviaoCaca != null || controleAviao != null || helicopteroExterno != null || c700TransporteAereo != null)
        {
            return "Executor aereo sem progresso";
        }

        return string.IsNullOrEmpty(executorControleAtual) ? "Sem executor de movimento" : "Sem progresso no executor " + executorControleAtual;
    }

    private bool PodeReemitirOrdemTravada(string causa)
    {
        if (string.IsNullOrEmpty(causa))
        {
            return true;
        }

        return !TextoContem(causa, "Sem combustivel")
               && !TextoContem(causa, "fora do NavMesh")
               && !TextoContem(causa, "desativado")
               && !TextoContem(causa, "aeroporto")
               && !TextoContem(causa, "Sem executor")
               && !TextoContem(causa, "Executor naval")
               && !TextoContem(causa, "Executor submarino")
               && !TextoContem(causa, "Executor aereo")
               && !TextoContem(causa, "caminho invalido");
    }

    private bool CausaExigeCancelamento(string causa)
    {
        return TextoContem(causa, "fora do NavMesh")
               || TextoContem(causa, "desativado")
               || TextoContem(causa, "Executor naval")
               || TextoContem(causa, "Executor submarino")
               || TextoContem(causa, "Executor aereo")
               || TextoContem(causa, "Sem executor");
    }

    private void CancelarOrdemIncompativel(string causa)
    {
        if (controleOrdemMovimento != null)
        {
            controleOrdemMovimento.Falhar(causa, Time.unscaledTime);
        }
        LimparDestinoOrdenado();
        proximaRecuperacaoMovimento = Time.unscaledTime + 4f;
        if (DiagnosticoDesempenhoJogo.CapturaAtiva)
        {
            DiagnosticoDesempenhoJogo.RegistrarEvento("OrdemCancelada", name + ": " + causa);
        }
    }

    private bool TextoContem(string texto, string trecho)
    {
        return !string.IsNullOrEmpty(texto)
               && !string.IsNullOrEmpty(trecho)
               && texto.IndexOf(trecho, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void RegistrarWatchdogBloqueado(string causa)
    {
        if (Time.unscaledTime < proximoRelatorioWatchdogBloqueado)
        {
            return;
        }

        proximoRelatorioWatchdogBloqueado = Time.unscaledTime + IntervaloRelatorioWatchdogBloqueado;
        string motivo = string.IsNullOrEmpty(causa) ? "causa nao identificada" : causa;
        DiagnosticoDesempenhoJogo.IncrementarContadorMetrica("orders_stuck_blocked");
        if (DiagnosticoDesempenhoJogo.CapturaAtiva)
        {
            DiagnosticoDesempenhoJogo.RegistrarEvento("OrdemBloqueada", name + ": " + motivo);
        }
    }

    void LimparDestinoOrdenado()
    {
        possuiDestinoOrdenado = false;
        ultimoDestinoOrdenado = Vector3.zero;
        tempoSemProgressoOrdem = 0f;
        reemissoesWatchdogOrdem = 0;
        if (ordemControleAtual == OrdemControleUnidade.Movendo || ordemControleAtual == OrdemControleUnidade.Recuando)
        {
            ordemControleAtual = OrdemControleUnidade.Ociosa;
        }
    }

    bool TentarDesenharLinhaFallback()
    {
        if (!possuiDestinoOrdenado)
        {
            return false;
        }

        float distancia = Vector3.Distance(transform.position, ultimoDestinoOrdenado);
        if (distancia <= 2.5f)
        {
            LimparDestinoOrdenado();
            return false;
        }

        linhaCaminho.positionCount = 2;
        linhaCaminho.SetPosition(0, transform.position + Vector3.up * 0.8f);
        linhaCaminho.SetPosition(1, ultimoDestinoOrdenado + Vector3.up * 0.8f);
        return true;
    }

    public void DefinirSelecao(bool estado)
    {
        selecionado = estado;
        
        if (anelSelecao != null) anelSelecao.SetActive(estado);
        
        if (estado)
        {
            if (linhaAlcance == null) CriarVisualAlcance();
            if (linhaCaminho == null) CriarVisualCaminho();
            
            if (linhaAlcance != null) linhaAlcance.gameObject.SetActive(true);
        }
        else
        {
            if (linhaAlcance != null) linhaAlcance.gameObject.SetActive(false);
            if (linhaCaminho != null) linhaCaminho.gameObject.SetActive(false);
        }
    }

    private void CancelarOrdemEspecial(bool redefinirEstado)
    {
        ComportamentoPatrulhaUniversal patrulhaUniversal = GetComponent<ComportamentoPatrulhaUniversal>();
        if (patrulhaUniversal != null)
        {
            patrulhaUniversal.Cancelar();
        }

        ComportamentoSeguirUniversal seguirUniversal = GetComponent<ComportamentoSeguirUniversal>();
        if (seguirUniversal != null)
        {
            seguirUniversal.Cancelar();
        }

        RestaurarVelocidadeOriginal();

        if (redefinirEstado && (ordemControleAtual == OrdemControleUnidade.Patrulhando || ordemControleAtual == OrdemControleUnidade.Seguindo))
        {
            ordemControleAtual = OrdemControleUnidade.Ociosa;
        }
    }

    private void AtualizarTrilhaOficial()
    {
        if (controleSubmarino != null)
        {
            dominioControleAtual = DominioControleUnidade.NavalSubmerso;
            executorControleAtual = nameof(ControleSubmarino);
            return;
        }

        if (helicopteroExterno != null || c700TransporteAereo != null || controleAviao != null || controleAviaoCaca != null || scriptVoo != null || ehAereo)
        {
            dominioControleAtual = DominioControleUnidade.Aereo;

            if (c700TransporteAereo != null) executorControleAtual = nameof(C700TransporteAereo);
            else if (helicopteroExterno != null) executorControleAtual = nameof(Helicoptero);
            else if (controleAviao != null) executorControleAtual = nameof(ControleAviao);
            else if (controleAviaoCaca != null) executorControleAtual = nameof(ControleAviaoCaca);
            else if (scriptVoo != null) executorControleAtual = nameof(VooHelicoptero);
            else executorControleAtual = "MovimentoAereoGenerico";

            return;
        }

        if (controleNavioRealista != null || GetComponent<IdentidadeNaval>() != null || TryGetComponent<NavioPetroleiro>(out _))
        {
            dominioControleAtual = DominioControleUnidade.NavalSuperficie;
            executorControleAtual = controleNavioRealista != null ? nameof(ControleNavioRealista) : "NavalAuxiliar";
            return;
        }

        dominioControleAtual = DominioControleUnidade.Terrestre;
        executorControleAtual = TryGetComponent<MovimentoRealTerrestre>(out _) ? nameof(MovimentoRealTerrestre) : nameof(NavMeshAgent);
    }

    private void AtualizarEstadoDeBloqueio()
    {
        bloqueioControleAtivo = false;
        motivoBloqueioControle = string.Empty;

        if (!CombustivelUnidade.PodeOperarObjeto(gameObject))
        {
            bloqueioControleAtivo = true;
            motivoBloqueioControle = "Sem combustivel";
            return;
        }

        // O vínculo com o aeroporto é uma autoridade automática de missão,
        // não uma indisponibilidade física. Uma ordem explícita deve poder
        // cancelar a patrulha automática e chegar ao executor do helicóptero;
        // combustível e bloqueio administrativo continuam sendo recusados
        // normalmente abaixo.

        if (bloqueioAdministrativoQuartel)
        {
            bloqueioControleAtivo = true;
            motivoBloqueioControle = string.IsNullOrWhiteSpace(motivoBloqueioAdministrativoQuartel)
                ? "Sem militares ativos para tripulacao"
                : motivoBloqueioAdministrativoQuartel;
        }
    }

    // A falta temporária de pessoal deixa a unidade inoperante para combate,
    // mas não deve transformar um navio já comprado em um objeto sem resposta
    // no mapa. Movimento, retorno e patrulha continuam possíveis; ataques e
    // missões ofensivas ainda passam pelo bloqueio administrativo.
    private bool PodeMoverSemTripulacao()
    {
        return bloqueioAdministrativoQuartel && (EhUnidadeNaval() || (identidadeUnidade != null && identidadeUnidade.tipoUnidade == TipoUnidade.Infantaria));
    }

    private void ValidarConflitosDeControle()
    {
        if (controleNavioRealista != null && navegacaoInteligenteNaval != null)
        {
            navegacaoInteligenteNaval.enabled = false;
            Debug.LogWarning($"[ControleUnidade] {name} ainda possui NavegacaoInteligenteNaval, mas essa trilha foi desativada. Remova o componente legado do objeto.", this);
        }

        if (controleSubmarino != null && controleNavioRealista != null)
        {
            Debug.LogError($"[ControleUnidade] {name} mistura executor submarino com executor naval de superficie. Essa unidade precisa de uma unica autoridade naval.", this);
        }

        if (helicopteroExterno != null && (controleAviao != null || c700TransporteAereo != null))
        {
            Debug.LogError($"[ControleUnidade] {name} mistura Helicoptero com controladores aereos de aviao/transporte. Essa combinacao nao e suportada na trilha oficial.", this);
        }

        // O C700 é uma aeronave de transporte com máquina de voo própria.
        // ControleAviao é legado e fica desligado no prefab para evitar
        // conflito de posição/rotação.
    }

    private void SincronizarModoCombateOficial()
    {
        bool passivo;
        string descricao;
        if (TryObterEstadoCombate(out passivo, out descricao))
        {
            if (descricao == "MISTO" && EhUnidadeNaval())
            {
                // Um navio com modos de armas divergentes adota o estado
                // seguro ao iniciar: nenhum subsistema dispara ate o jogador
                // selecionar explicitamente ATIVO.
                DefinirModoCombate(false);
                return;
            }

            modoCombateOficialAtivo = !passivo;
        }
    }
}
