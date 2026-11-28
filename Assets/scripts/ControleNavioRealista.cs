using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Hegemonia.RTS;

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Rigidbody))]
public class ControleNavioRealista : MonoBehaviour
{
    private const float RaioPreparacaoNavMesh = 45f;
    private const float RaioDestinoNavMesh = 90f;

    public enum ModoNavegacaoNaval
    {
        DiretaSobreAgua,
        NavMeshHibrida
    }

    [Header("Configurações Físicas (Hardcore)")]
    [Tooltip("Tempo em segundos para ir de 0% a 100% de potência.")]
    public float tempoAceleracao = 8.0f; // Demorado, como pedido
    [Tooltip("Tempo em segundos para perder velocidade natural (sem motor). Coasting.")]
    public float tempoDesaceleracao = 15.0f; 
    [Tooltip("Tempo para parar usando 'Reversão Total'.")]
    public float tempoParadaEmergencia = 10.0f;
    [Tooltip("Velocidade máxima em nós (aproximado em unidades Unity).")]
    public float velocidadeMaxima = 12.0f;
    [Tooltip("Velocidade de resposta do leme (graus por segundo).")]
    public float velocidadeLeme = 5.0f; // Leme lento
    [Tooltip("Angulo máximo de curva por segundo em velocidade máxima.")]
    public float curvaMaximaGraus = 10.0f; // Raio largo
    
    [Header("Hidrodinâmica Visual")]
    [Tooltip("Inclinação lateral (Roll) ao virar. Positivo = tomba para fora (realista).")]
    public float coeficienteAderna = 2.5f; 
    [Tooltip("Altura das ondas para o balanço (Heave).")]
    public float alturaOnda = 0.5f;
    [Tooltip("Frequência do balanço passivo.")]
    public float frequenciaOnda = 0.2f;
    [Tooltip("Arrasto natural da água (fricção). Aumente se o navio desliza demais.")]
    public float arrastoPassivo = 0.5f;
    [Tooltip("Distância para considerar que chegou.")]
    public float distanciaChegada = 15.0f;

    [Header("Ajuste de Altura (Navio / Submarino)")]
    [Tooltip("Valor Positivo = Mais alto (flutuando). Negativo = Mais fundo (submarino).")]
    public float offsetAlturaAgua = 0.0f; 
    
    // Mantido para compatibilidade interna, mas agora somado ao offset
    [HideInInspector] public float profundidadeVisual = 0f;

    [Header("Manobra de Ré")]
    [Tooltip("Ângulo mínimo para entrar em manobra de ré quando o alvo está muito atrás.")]
    public float anguloEntradaManobraRe = 120f;
    [Tooltip("Ângulo em que a manobra de ré é encerrada e o navio volta a avançar.")]
    public float anguloSaidaManobraRe = 70f;
    [Tooltip("Tempo máximo da manobra de ré antes de forçar retorno à navegação frontal.")]
    public float duracaoMaximaManobraRe = 2.5f;
    [Tooltip("Potência aplicada durante a manobra de ré.")]
    public float potenciaManobraRe = -0.5f;

    [Header("Referências Visuais")]
    public ParticleSystem bigodeiraProa; // Espuma na frente
    public TrailRenderer rastroEsteira;  // Rastro longo
    public ParticleSystem turbulenciaPopa; // Cavitação atrás
    public Transform modelo3D; // O casco visual para rotacionar
    [Tooltip("Mantém os Creates e pontos operacionais alinhados ao mesmo balanço visual do casco.")]
    public bool aplicarBalancoAosCreates = true;
    [Tooltip("Grupo dos Creates que deve acompanhar o balanço. Se vazio, procura automaticamente OperacoesAereasV2.")]
    public Transform grupoCreatesOperacoes;
    [Tooltip("Antena ou radar que gira em sentido horizontal.")]
    public Transform antenaRadar;
    [Tooltip("Velocidade de rotação da antena em graus por segundo.")]
    public float velocidadeAntena = 60f;

    [Header("Áudio e Energia")]
    public ModoOperacao modoOperacao = ModoOperacao.Ativo;
    [Header("Navegação")]
    [Tooltip("Navios usam rota aquática e leme diretamente por padrão. O NavMesh fica opcional para cenas que realmente tenham uma malha naval válida.")]
    public ModoNavegacaoNaval modoNavegacao = ModoNavegacaoNaval.DiretaSobreAgua;
    public AudioClip somMotorParado;
    public AudioClip somMotorMovimento;
    private AudioSource fonteAudio;
    private float tempoInatividade = 0f;
    private bool estaDesligado = false;
    private bool estaAncorado = false;
    public bool EstaAncorado => estaAncorado;
    public bool EstaDesligado => estaDesligado;
    public bool EstaLigando => tempoInicioTransicaoEstado > 0f && (Time.time - tempoInicioTransicaoEstado < DuracaoTransicaoEstado);
    private float tempoInicioTransicaoEstado = -1f;
    private const float DuracaoTransicaoEstado = 2.5f;
    private bool paradoPorFaltaDeCombustivel;
    private string ultimoMotivoRecusaDestino = string.Empty;
    public string UltimoMotivoRecusaDestino => ultimoMotivoRecusaDestino;

    [Header("Sistema de Torpedos")]
    [Tooltip("Se true, este navio pode lançar torpedos.")]
    public bool possuiTorpedos = false;
    [Tooltip("Locais de lançamento de torpedos.")]
    public Transform[] tubosTorpedo = new Transform[2];
    [Tooltip("Prefab do torpedo.")]
    public GameObject prefabTorpedo;
    [Tooltip("Número de torpedos disponíveis.")]
    public int torpedosDisponiveis = 4;
    [Tooltip("Alcance máximo dos torpedos.")]
    public float alcanceTorpedos = 600f;
    [Tooltip("Cooldown entre lançamentos.")]
    public float cooldownTorpedo = 5f;
    [Tooltip("Ângulo máximo para lançar torpedo (em relação à frente do navio).")]
    public float anguloMaximoLancamento = 90f;
    [Tooltip("Se true, torpedos disparam automaticamente contra alvos navais quando o comando ATIVO estiver ligado.")]
    public bool torpedosNoModoAtivo = true;
    [Tooltip("Intervalo de busca de alvos para torpedos no modo ativo.")]
    public float intervaloBuscaTorpedoAtivo = 0.75f;

    public enum ModoOperacao
    {
        Ativo,   // Sempre ligado
        Passivo  // Desliga após 20s parado
    }

    public enum ArmamentoHud
    {
        Automatico,
        Torpedo
    }

    // Estado Interno (Simulação)
    private NavMeshAgent agente;
    private Rigidbody rb;
    private Vector3 velocidadeVetorial = Vector3.zero; // Vector de inércia real
    public float VelocidadeAtual => velocidadeVetorial.magnitude;
    private float potenciaAlvo = 0f; // -1 a 1 (Input)
    private float potenciaAtual = 0f; // -1 a 1 (RPM do eixo)
    private float anguloLemeAtual = 0f; // -1 a 1 (Posição do Leme)
    private Vector3 destinoAtual;
    private bool temDestino = false;
    public bool TemDestinoAtivo => temDestino;
    private readonly List<Vector3> rotaAguaAtual = new List<Vector3>(16);
    private int indiceRotaAgua;
    
    // Variáveis auxiliares visual
    private float tempoVibracao = 0f;
    private float offsetOnda;
    private Quaternion rotacaoInicialModelo;
    private Vector3 posicaoInicialModelo = Vector3.zero;
    private Vector3 posicaoInicialGrupoCreates = Vector3.zero;
    private Quaternion rotacaoInicialGrupoCreates = Quaternion.identity;
    private bool grupoCreatesInicializado;
    private IdentidadeNaval identidade;
    private bool ajusteInicialFlutuacaoVerificado = false;
    private float tempoAssistenciaSaida = 0f;
    private Vector3 destinoAssistenciaSaida = Vector3.zero;
    private bool manobraReAtiva = false;
    private float tempoRestanteManobraRe = 0f;
    private readonly EstadoOtimizacaoTatica estadoOtimizacao = new EstadoOtimizacaoTatica();
    private float proximoReplanDestino;
    private float proximaTentativaRecuperacaoRota;
    private Vector3 ultimoDestinoAplicado = Vector3.zero;
    // Referências estáveis: evita procurar componentes e o estado da cena em
    // todos os frames de cada navio durante a navegação.
    private ControleUnidade controleUnidadeCache;
    private bool ehCenaDeMenuCache;
    // Algumas cenas possuem água navegável sem NavMesh. Nesse caso o navio
    // continua usando a simulação hidrodinâmica, sem repetir o mesmo aviso a
    // cada frame de patrulha.
    private float proximoAvisoSemNavMesh;
    // A navegação permanece por frame para conservar resposta e suavidade.
    // Efeitos, áudio e chamadas nativas do agente usam ticks independentes,
    // evitando que dezenas/centenas de navios disputem trabalho redundante.
    private float proximoTickVisual;
    private float proximoTickAudio;
    private float nivelMarCache;
    private float proximaAtualizacaoNivelMar;
    private Vector3 ultimaPosicaoAgenteAplicada;
    private float ultimoBaseOffsetAgente;
    private bool poseAgenteCacheValida;
    private ParticleSystem fumacaChamineAutomatica;
    
    // Estado dos torpedos
    private bool[] tubosTorpedoUsados;
    private int totalTubosValidos = 0;
    private float proximoLancamentoTorpedo = 0f;
    private float proximaBuscaTorpedoAtivo = 0f;
    private bool modoCombateTorpedosAtivo = false;
    private ArmamentoHud armamentoSelecionadoHud = ArmamentoHud.Automatico;
    public int MaximoTorpedosConfigurado => Mathf.Max(0, totalTubosValidos * 2);
    public ArmamentoHud ArmamentoSelecionadoHud => armamentoSelecionadoHud;
    public bool TemTuboTorpedoConfigurado
    {
        get
        {
            if (tubosTorpedo == null) return false;
            for (int i = 0; i < tubosTorpedo.Length; i++)
                if (tubosTorpedo[i] != null) return true;
            return false;
        }
    }

    public bool DefinirArmamentoHud(ArmamentoHud armamento)
    {
        if (armamento == ArmamentoHud.Torpedo
            && (!possuiTorpedos || prefabTorpedo == null || prefabTorpedo.GetComponent<Torpedo>() == null || !TemTuboTorpedoConfigurado))
        {
            return false;
        }
        armamentoSelecionadoHud = armamento;
        proximaBuscaTorpedoAtivo = 0f;
        return true;
    }
    private IdentidadeUnidade minhaIdentidade;
    private static readonly Collider[] bufferAlvosTorpedo = new Collider[96];
    private static readonly List<IdentidadeUnidade> unidadesRegistradasTorpedo = new List<IdentidadeUnidade>(256);
    private readonly Dictionary<int, Coroutine> pousosHelicopterosCreaty = new Dictionary<int, Coroutine>();
    private readonly Dictionary<int, Transform> vagasReservadasHelicopterosCreaty = new Dictionary<int, Transform>();
    private readonly List<int> reservasHelicopterosCreatyParaRemover = new List<int>(8);
    private float proximaLimpezaReservasHelicopterosCreaty;

    /// <summary>True quando este navio tem ao menos uma vaga de convés conectada a um Creaty próprio.</summary>
    public bool PodeReceberHelicopterosCreaty
    {
        get
        {
            PontoPousoHelicopteroNaval[] pontos = GetComponentsInChildren<PontoPousoHelicopteroNaval>(true);
            for (int i = 0; i < pontos.Length; i++)
                if (pontos[i] != null && pontos[i].EstaConectadoAoNavio(this)) return true;
            return false;
        }
    }

    public bool SolicitarPousoHelicopteroCreaty(Helicoptero heli)
    {
        if (!PodeReceberHelicopterosCreaty || !HelicopteroPertenceAoTime(heli)) return false;
        int heliId = heli.GetInstanceID();
        if (pousosHelicopterosCreaty.TryGetValue(heliId, out Coroutine pousoAtual) && pousoAtual != null)
            StopCoroutine(pousoAtual);

        Transform vaga = ObterVagaCreatyLivre(heli);
        if (vaga == null) return false;
        vagasReservadasHelicopterosCreaty[heliId] = vaga;
        heli.transform.SetParent(null, true);
        heli.VincularTemporariamenteAoNavio(vaga);
        heli.CancelarMissaoAeroporto();
        pousosHelicopterosCreaty[heliId] = StartCoroutine(RotinaPousoHelicopteroCreaty(heli, vaga, heliId));
        return true;
    }

    public bool TentarServirHelicopteroCreaty(Helicoptero heli)
    {
        if (!HelicopteroPertenceAoTime(heli) || !heli.EstaEstacionadoNoAeroporto()) return false;
        Transform vaga = heli.ObterVagaAeroporto();
        if (vaga == null || !VagaCreatyPertenceAoNavio(vaga)) return false;

        bool serviu = false;
        CombustivelUnidade combustivel = heli.GetComponent<CombustivelUnidade>();
        if (combustivel != null && combustivel.usaCombustivel)
            serviu |= ServicoAbastecimento.TentarAbastecer(combustivel,
                combustivel.Capacidade - combustivel.CombustivelAtual, out _);

        LancadorMisselCaca[] misseisCaca = heli.GetComponentsInChildren<LancadorMisselCaca>(true);
        for (int i = 0; i < misseisCaca.Length; i++)
            if (misseisCaca[i] != null) { misseisCaca[i].RecarregarCompletoNaBase(); serviu = true; }
        LancadorMisseis[] misseis = heli.GetComponentsInChildren<LancadorMisseis>(true);
        for (int i = 0; i < misseis.Length; i++)
            if (misseis[i] != null) { misseis[i].municaoAtual = misseis[i].municaoMaxima; serviu = true; }
        SistemaArmamentoHelice[] canhoes = heli.GetComponentsInChildren<SistemaArmamentoHelice>(true);
        for (int i = 0; i < canhoes.Length; i++)
            if (canhoes[i] != null) { canhoes[i].RecarregarCompletoNaBase(); serviu = true; }
        return serviu;
    }

    private IEnumerator RotinaPousoHelicopteroCreaty(Helicoptero heli, Transform vaga, int heliId)
    {
        if (heli == null || vaga == null) yield break;
        heli.IniciarPousoEmVagaMovel(vaga);
        float tempo = 0f;
        const float timeout = 60f;
        while (tempo < timeout && heli != null && vaga != null && heli.EstaSobControleDoAeroporto() == false)
        {
            tempo += Time.deltaTime;
            heli.AtualizarPousoEmVagaMovel(vaga);
            if (!heli.estaVoando && !heli.EstaEmPreparacaoDecolagem())
            {
                heli.FixarEmVagaMovel(vaga, transform);
                break;
            }
            yield return null;
        }
        pousosHelicopterosCreaty.Remove(heliId);
        if (heli == null || !heli.EstaEstacionadoNoAeroporto())
        {
            vagasReservadasHelicopterosCreaty.Remove(heliId);
            yield break;
        }
    }

    private Transform ObterVagaCreatyLivre(Helicoptero heli)
    {
        PontoPousoHelicopteroNaval[] pontos = GetComponentsInChildren<PontoPousoHelicopteroNaval>(true);
        for (int i = 0; i < pontos.Length; i++)
        {
            PontoPousoHelicopteroNaval ponto = pontos[i];
            if (ponto == null || !ponto.EstaConectadoAoNavio(this)) continue;
            Transform vaga = ponto.transform;
            bool ocupada = false;
            foreach (KeyValuePair<int, Transform> reserva in vagasReservadasHelicopterosCreaty)
                if (reserva.Key != heli.GetInstanceID() && reserva.Value == vaga) { ocupada = true; break; }
            if (ocupada) continue;
            Helicoptero[] estacionados = FindObjectsByType<Helicoptero>(FindObjectsSortMode.None);
            for (int h = 0; h < estacionados.Length; h++)
                if (estacionados[h] != null && estacionados[h] != heli && estacionados[h].EstaEstacionadoNoAeroporto()
                    && estacionados[h].ObterVagaAeroporto() == vaga) { ocupada = true; break; }
            if (!ocupada) return vaga;
        }
        return null;
    }

    private void LimparReservasHelicopterosCreaty()
    {
        if (Time.unscaledTime < proximaLimpezaReservasHelicopterosCreaty) return;
        proximaLimpezaReservasHelicopterosCreaty = Time.unscaledTime + 1f;
        if (vagasReservadasHelicopterosCreaty.Count == 0) return;

        Helicoptero[] helicos = FindObjectsByType<Helicoptero>(FindObjectsSortMode.None);
        reservasHelicopterosCreatyParaRemover.Clear();
        foreach (KeyValuePair<int, Transform> reserva in vagasReservadasHelicopterosCreaty)
        {
            if (pousosHelicopterosCreaty.ContainsKey(reserva.Key)) continue;
            Helicoptero dono = null;
            for (int i = 0; i < helicos.Length; i++)
                if (helicos[i] != null && helicos[i].GetInstanceID() == reserva.Key) { dono = helicos[i]; break; }
            if (dono == null || !dono.EstaEstacionadoNoAeroporto() || dono.ObterVagaAeroporto() != reserva.Value)
                reservasHelicopterosCreatyParaRemover.Add(reserva.Key);
        }
        for (int i = 0; i < reservasHelicopterosCreatyParaRemover.Count; i++)
            vagasReservadasHelicopterosCreaty.Remove(reservasHelicopterosCreatyParaRemover[i]);
    }

    private bool VagaCreatyPertenceAoNavio(Transform vaga)
    {
        if (vaga == null) return false;
        PontoPousoHelicopteroNaval ponto = vaga.GetComponent<PontoPousoHelicopteroNaval>();
        return ponto != null && ponto.EstaConectadoAoNavio(this);
    }

    private bool HelicopteroPertenceAoTime(Helicoptero heli)
    {
        if (heli == null) return false;
        IdentidadeUnidade identidadeNavio = GetComponent<IdentidadeUnidade>() ?? GetComponentInChildren<IdentidadeUnidade>(true);
        IdentidadeUnidade identidadeHeli = heli.GetComponent<IdentidadeUnidade>() ?? heli.GetComponentInChildren<IdentidadeUnidade>(true);
        return identidadeNavio != null && identidadeHeli != null && identidadeNavio.teamID > 0
            && identidadeHeli.teamID == identidadeNavio.teamID;
    }

    void Awake()
    {
        agente = GetComponent<NavMeshAgent>();
        rb = GetComponent<Rigidbody>();
        controleUnidadeCache = GetComponent<ControleUnidade>();
        if (controleUnidadeCache == null)
            controleUnidadeCache = GetComponentInParent<ControleUnidade>();
        ehCenaDeMenuCache = ConfiguracaoCenasJogo.EhCenaDeMenu(SceneManager.GetActiveScene().name);
        identidade = GetComponent<IdentidadeNaval>();
        if (identidade == null)
            identidade = GetComponentInChildren<IdentidadeNaval>();

        // Correção de Robustez: Adiciona Rigidbody se faltar
        if (rb == null)
        {
            rb = gameObject.AddComponent<Rigidbody>();
            Debug.LogWarning($"[ControleNavioRealista] Rigidbody adicionado automaticamente ao {name}.");
        }
        EstabilizarRigidbodyDaSimulacao();

        if (agente != null)
        {
            agente.updatePosition = false; // Nós controlamos a posição (Soft-Sim)
            agente.updateRotation = false; // Nós controlamos a rotação (Physics)
            agente.acceleration = 9999; // Agente "NavMesh" instantâneo, nós seguimos ele
            if (modoNavegacao == ModoNavegacaoNaval.DiretaSobreAgua)
            {
                // Água não precisa de um agente terrestre. Desabilitar o
                // componente evita tentativas nativas de criar um agente em
                // regiões sem NavMesh e mantém a rota aquática funcionando.
                agente.enabled = false;
            }
        }
        else
        {
            Debug.LogError("[ControleNavioRealista] NavMeshAgent não encontrado!");
        }

        offsetOnda = Random.Range(0f, 100f);

        if (modelo3D == null && transform.childCount > 0)
            modelo3D = transform.GetChild(0);

        if (modelo3D != null)
        {
            rotacaoInicialModelo = modelo3D.localRotation;
            posicaoInicialModelo = modelo3D.localPosition;
        }

        InicializarGrupoCreatesOperacoes();

        // Configuração de Áudio
        fonteAudio = GetComponent<AudioSource>();
        if (fonteAudio == null)
            fonteAudio = gameObject.AddComponent<AudioSource>();
            
        fonteAudio.loop = true;
        fonteAudio.spatialBlend = 1.0f; // 3D Sound
        fonteAudio.playOnAwake = false;
        AudioClip somNavios = AudioRuntime.ObterAudioNavios();
        if (somNavios != null)
        {
            // O mesmo loop identifica o navio ligado, parado ou em movimento.
            // Se o recurso estiver ausente, os clipes configurados no prefab
            // continuam sendo usados como antes.
            somMotorParado = somNavios;
            somMotorMovimento = somNavios;
        }

        // Garante que os efeitos começam desligados
        if(bigodeiraProa) bigodeiraProa.Stop();
        if(turbulenciaPopa) turbulenciaPopa.Stop();
        GarantirFumacaChamine();

        // Inicializar sistema de torpedos
        minhaIdentidade = GetComponent<IdentidadeUnidade>();
        if (possuiTorpedos && prefabTorpedo != null)
        {
            totalTubosValidos = 0;
            for (int i = 0; i < tubosTorpedo.Length; i++)
            {
                if (tubosTorpedo[i] != null) totalTubosValidos++;
            }
            tubosTorpedoUsados = new bool[tubosTorpedo.Length];
            PoolDeObjetosCombate.Prewarm(prefabTorpedo, Mathf.Clamp(totalTubosValidos > 0 ? totalTubosValidos : 2, 2, 4));
        }
    }

    void Start()
    {
        EstabilizarRigidbodyDaSimulacao();
        if (ehCenaDeMenuCache)
        {
            return;
        }

        if (GlobalTerrainStreamer.Instance != null
            && name.IndexOf("Enterprise", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            offsetAlturaAgua += 5f;
        }

        // A navegação usa o plano do mar. Assim que sai do estaleiro, o
        // casco recebe a altura correta sem esperar a primeira ordem.
        float nivelMar = ObterNivelMarCacheado();
        Vector3 posicaoInicial = transform.position;
        posicaoInicial.y = nivelMar + profundidadeVisual + offsetAlturaAgua;
        transform.position = posicaoInicial;
        poseAgenteCacheValida = false;
    }

    private void EstabilizarRigidbodyDaSimulacao()
    {
        if (rb == null)
        {
            return;
        }

        rb.useGravity = false;
        // Corpos que ja chegam cinemáticos nao aceitam escrita de velocidade
        // no Unity 6. Só zeramos a física quando ela ainda está habilitada.
        if (rb.isKinematic) return;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;
    }

    void Update()
    {
        if (ehCenaDeMenuCache)
        {
            return;
        }

        long inicioUpdate = InfraPerformanceGameplay.MarcarInicioMedicao();
        try
        {
            LimparReservasHelicopterosCreaty();
            AtualizarEstadoOtimizacao();
            if (agente == null) return;

            if (tempoAssistenciaSaida > 0f)
            {
                tempoAssistenciaSaida = Mathf.Max(0f, tempoAssistenciaSaida - Time.deltaTime);
                if (tempoAssistenciaSaida <= 0f)
                {
                    destinoAssistenciaSaida = Vector3.zero;
                }
            }

            if (!CombustivelUnidade.PodeOperarObjeto(gameObject))
            {
                if (!paradoPorFaltaDeCombustivel)
                {
                    paradoPorFaltaDeCombustivel = true;
                    PararPorFaltaDeCombustivel();
                }
                AtualizarEfeitosVisuaisOtimizados();
                AtualizarAudioOtimizados();
                return;
            }
            paradoPorFaltaDeCombustivel = false;

            // 0. VERIFICAÇÃO DE ATIVIDADE
            float intervaloLogica = InfraPerformanceGameplay.ResolverIntervalo(0.25f, estadoOtimizacao, true, true);
            if (InfraPerformanceGameplay.DeveExecutar(this, ref estadoOtimizacao.proximoTickLogica, intervaloLogica))
            {
                long inicioLogica = InfraPerformanceGameplay.MarcarInicioMedicao();
                VerificarInatividade();
                InfraPerformanceGameplay.RegistrarTempoDecorrido(CategoriaBudgetGameplay.Logistica, inicioLogica);
            }

            // 1-3. INPUT, MOTOR E MOVIMENTO
            // Um navio estacionado sem ordem não precisa recalcular entrada,
            // aceleração, leme e posição a cada frame. A ordem seguinte volta
            // a marcar temDestino/potenciaAlvo e reativa o caminho completo
            // imediatamente; visual, audio, combustivel e armas continuam
            // sendo processados abaixo.
            bool precisaSimularMovimento = !estaAncorado && !estaDesligado && (temDestino
                || manobraReAtiva
                || Mathf.Abs(potenciaAlvo) > 0.05f
                || Mathf.Abs(potenciaAtual) > 0.05f
                || velocidadeVetorial.sqrMagnitude > 0.25f);
            if (precisaSimularMovimento)
            {
                // 1. INPUT (IA ou Player via NavMesh)
                CalcularInputNavegacao();

                // 2. SIMULAÇÃO DE MOTOR E HELICE
                SimularMotor();

                // 3. DIN MICA DE MOVIMENTO (Inércia e Drift)
                SimularFisicaMovimento();
            }
            else
            {
                potenciaAtual = Mathf.MoveTowards(potenciaAtual, 0f, Time.deltaTime * 0.8f);
                anguloLemeAtual = Mathf.MoveTowards(anguloLemeAtual, 0f, Time.deltaTime * velocidadeLeme * 2f);
                velocidadeVetorial = Vector3.MoveTowards(velocidadeVetorial, Vector3.zero, Time.deltaTime * 2f);
            }

            // 4. VISUAIS
            AtualizarEfeitosVisuaisOtimizados();

            // 5. AUDIO
            AtualizarAudioOtimizados();

            float intervaloArma = InfraPerformanceGameplay.ResolverIntervalo(0.22f, estadoOtimizacao, true, true);
            if (InfraPerformanceGameplay.DeveExecutar(this, ref estadoOtimizacao.proximoTickSensor, intervaloArma))
            {
                long inicioArma = InfraPerformanceGameplay.MarcarInicioMedicao();
                if (modoOperacao == ModoOperacao.Ativo)
                {
                    TentarAtaqueTorpedoModoAtivo();
                }
                InfraPerformanceGameplay.RegistrarTempoDecorrido(CategoriaBudgetGameplay.Arma, inicioArma);
            }
        }
        finally
        {
            InfraPerformanceGameplay.RegistrarTempoDecorrido(CategoriaBudgetGameplay.Naval, inicioUpdate);
        }
    }

    private void AtualizarEstadoOtimizacao()
    {
        // ControleUnidade pode ser adicionado pela seleção depois do Awake
        // (caso do prefab logístico). Atualiza a referência sem alterar o
        // executor naval nem criar um segundo caminho de movimento.
        if (controleUnidadeCache == null)
        {
            controleUnidadeCache = GetComponent<ControleUnidade>()
                ?? GetComponentInParent<ControleUnidade>();
        }

        bool selecionado = controleUnidadeCache != null && controleUnidadeCache.selecionado;
        bool engajado = temDestino || Mathf.Abs(potenciaAtual) > 0.05f || velocidadeVetorial.sqrMagnitude > 0.25f;
        // Apenas navios selecionados, em movimento ou em uma situação de
        // combate devem receber prioridade máxima. Antes, todos os navios
        // eram marcados como "heroicos", anulando o LOD de simulação distante.
        InfraPerformanceGameplay.AtualizarEstadoBase(estadoOtimizacao, transform, selecionado, engajado, false, 220f, 520f);
    }

    void VerificarInatividade()
    {
        // Se tem destino ou velocidade considerável (ou input de potencia), está ativo
        // Consideramos "Função" como ter um destino ou estar se movendo por propulsão
        if (temDestino || Mathf.Abs(potenciaAtual) > 0.05f || velocidadeVetorial.magnitude > 0.5f)
        {
            tempoInatividade = 0f;
            if (estaDesligado) estaDesligado = false; // Acorda instantaneamente se tiver atividade
        }
        else
        {
            tempoInatividade += Time.deltaTime;
        }

        // Regra de Desligamento no Modo Passivo
        if (modoOperacao == ModoOperacao.Passivo && tempoInatividade > 20.0f)
        {
            estaDesligado = true;
        }
    }

    void CalcularInputNavegacao()
    {
        if (!AgenteProntoParaLeitura())
        {
            // Fallback aquático: pontos de patrulha ficam na água e nem sempre
            // têm NavMesh. Ainda assim a mesma física do navio deve obedecer à
            // ordem de movimento, ataque ou patrulha recebida.
            if (!temDestino || destinoAtual == Vector3.zero)
            {
                potenciaAlvo = 0f;
                manobraReAtiva = false;
                tempoRestanteManobraRe = 0f;
                anguloLemeAtual = Mathf.MoveTowards(anguloLemeAtual, 0f, Time.deltaTime * velocidadeLeme);
                return;
            }

            Vector3 direcaoFallback = destinoAtual - transform.position;
            direcaoFallback.y = 0f;
            float distanciaFallback = direcaoFallback.magnitude;
            if (distanciaFallback <= distanciaChegada)
            {
                if (AvancarRotaAgua())
                {
                    potenciaAlvo = 0f;
                    return;
                }

                potenciaAlvo = 0f;
                temDestino = false;
                manobraReAtiva = false;
                tempoRestanteManobraRe = 0f;
                return;
            }

            direcaoFallback.Normalize();
            float anguloFallback = Vector3.SignedAngle(transform.forward, direcaoFallback, Vector3.up);
            anguloLemeAtual = Mathf.MoveTowards(
                anguloLemeAtual,
                Mathf.Clamp(anguloFallback / 30f, -1f, 1f),
                Time.deltaTime * velocidadeLeme);
            potenciaAlvo = distanciaFallback < 40f
                ? Mathf.Clamp01(distanciaFallback / 40f)
                : 1f;
            return;
        }

        if (agente.pathPending)
        {
            temDestino = true;
            return;
        }

        float distanciaDoPontoRota = Vector3.Distance(transform.position, destinoAtual);
        if (temDestino && destinoAtual != Vector3.zero
            && (!agente.hasPath || agente.pathStatus == NavMeshPathStatus.PathInvalid)
            && distanciaDoPontoRota >= distanciaChegada)
        {
            Vector3 direcaoDireta = destinoAtual - transform.position;
            direcaoDireta.y = 0f;
            if (direcaoDireta.sqrMagnitude > 0.001f)
            {
                direcaoDireta.Normalize();
                float anguloDireto = Vector3.SignedAngle(transform.forward, direcaoDireta, Vector3.up);
                anguloLemeAtual = Mathf.MoveTowards(
                    anguloLemeAtual,
                    Mathf.Clamp(anguloDireto / 30f, -1f, 1f),
                    Time.deltaTime * velocidadeLeme);
                potenciaAlvo = distanciaDoPontoRota < 40f
                    ? Mathf.Clamp01(distanciaDoPontoRota / 40f)
                    : 1f;
                return;
            }
        }

        if (!agente.hasPath && velocidadeVetorial.magnitude < 0.1f)
        {
            potenciaAlvo = 0f;
            temDestino = false;
            manobraReAtiva = false;
            tempoRestanteManobraRe = 0f;
            return;
        }

        float distancia = agente.remainingDistance;
        
        // Ponto de chegada sem freio brusco longe
        if (distancia < distanciaChegada || distanciaDoPontoRota < distanciaChegada || !agente.hasPath)
        {
            if (AvancarRotaAgua())
            {
                potenciaAlvo = 0f;
                return;
            }

            potenciaAlvo = 0f;
            temDestino = false;
            manobraReAtiva = false;
            tempoRestanteManobraRe = 0f;
            return;
        }

        temDestino = true;
        
        // Alvo no horizonte (Navigation Waypoint)
        Vector3 direcaoAlvo = agente.steeringTarget - transform.position;
        direcaoAlvo.y = 0f;
        if (direcaoAlvo.sqrMagnitude < 0.001f && destinoAtual != Vector3.zero)
        {
            direcaoAlvo = destinoAtual - transform.position;
            direcaoAlvo.y = 0f;
        }

        if (direcaoAlvo.sqrMagnitude > 0.001f)
        {
            direcaoAlvo.Normalize();
        }

        if (tempoAssistenciaSaida > 0f && destinoAssistenciaSaida != Vector3.zero)
        {
            Vector3 direcaoSaida = destinoAssistenciaSaida - transform.position;
            direcaoSaida.y = 0f;
            if (direcaoSaida.sqrMagnitude > 1f)
            {
                direcaoSaida.Normalize();
                direcaoAlvo = Vector3.Slerp(direcaoAlvo, direcaoSaida, 0.8f).normalized;
            }
        }

        float angulo = Vector3.SignedAngle(transform.forward, direcaoAlvo, Vector3.up);
        float velocidadeLongitudinal = Vector3.Dot(velocidadeVetorial, transform.forward);
        float velocidadeAbsoluta = Mathf.Abs(velocidadeLongitudinal);

        // O LEME vira proporcional ao angulo (30 graus é o suficiente pra dar leme máximo)
        float inputLeme = Mathf.Clamp(angulo / 30.0f, -1f, 1f);

        // NUNCA PODE PARAR PARA VIRAR. Se o jogador mandou ir, o navio acelera para frente e vai corrigindo o Leme!
        // Aceleração total a menos que esteja muito perto do destino (freio d'água)
        if (distancia < 40.0f)
        {
            potenciaAlvo = Mathf.Clamp01(distancia / 40.0f);
        }
        else
        {
            potenciaAlvo = 1.0f; // Força total em frente, desenhando o arco gigantesco característico de navios!
        }

        bool podeEntrarManobraRe = tempoAssistenciaSaida <= 0f
            && Mathf.Abs(angulo) >= anguloEntradaManobraRe
            && velocidadeAbsoluta < 1.0f
            && distancia > 20f;

        if (!manobraReAtiva && podeEntrarManobraRe)
        {
            manobraReAtiva = true;
            tempoRestanteManobraRe = Mathf.Max(0.5f, duracaoMaximaManobraRe);
        }

        if (manobraReAtiva)
        {
            tempoRestanteManobraRe = Mathf.Max(0f, tempoRestanteManobraRe - Time.deltaTime);
            inputLeme = -Mathf.Clamp(angulo / 30.0f, -1f, 1f);
            potenciaAlvo = potenciaManobraRe;

            bool podeSairDaManobraRe = Mathf.Abs(angulo) <= anguloSaidaManobraRe
                || distancia <= 20f
                || tempoRestanteManobraRe <= 0f
                || velocidadeLongitudinal > 1.5f;

            if (podeSairDaManobraRe)
            {
                manobraReAtiva = false;
                tempoRestanteManobraRe = 0f;
            }
        }

        // Movimento do leme hidráulico macio
        anguloLemeAtual = Mathf.MoveTowards(anguloLemeAtual, inputLeme, Time.deltaTime * velocidadeLeme);
    }

    bool AgenteProntoParaLeitura()
    {
        return modoNavegacao == ModoNavegacaoNaval.NavMeshHibrida
            && agente != null
            && agente.enabled
            && agente.isActiveAndEnabled
            && agente.isOnNavMesh;
    }

    private void AtualizarEfeitosVisuaisOtimizados()
    {
        float intervalo = InfraPerformanceGameplay.ResolverIntervalo(0.033f, estadoOtimizacao, false, true);
        if (InfraPerformanceGameplay.DeveExecutar(this, ref proximoTickVisual, intervalo))
        {
            AtualizarEfeitosVisuais();
        }
    }

    private void AtualizarAudioOtimizados()
    {
        float intervalo = InfraPerformanceGameplay.ResolverIntervalo(0.10f, estadoOtimizacao, false, true);
        if (InfraPerformanceGameplay.DeveExecutar(this, ref proximoTickAudio, intervalo))
        {
            AtualizarAudio();
        }
    }

    bool TentarPrepararAgenteParaNavegacao()
    {
        if (modoNavegacao != ModoNavegacaoNaval.NavMeshHibrida
            || agente == null
            || !gameObject.activeInHierarchy)
        {
            return false;
        }

        try
        {
            int areaMask = agente.areaMask;
            if (areaMask == 0)
            {
                areaMask = 1 << 3;
            }

            Vector3 origemAgua = transform.position;
            origemAgua.y = NavalPlacementResolver.ResolveSeaLevel();
            if (NavalPlacementResolver.TryResolveWaterSpawn(origemAgua, transform.forward, 0f, 220f, out Vector3 pontoAgua, out _, out _))
            {
                origemAgua = pontoAgua;
            }

            bool pontoNavMeshValido = NavMesh.SamplePosition(origemAgua, out NavMeshHit hit, RaioPreparacaoNavMesh, areaMask) && hit.hit;
            if (!agente.enabled)
            {
                if (!pontoNavMeshValido)
                {
                    return false;
                }
                agente.enabled = true;
            }

            if (!agente.isOnNavMesh && pontoNavMeshValido)
            {
                agente.Warp(hit.position);
                poseAgenteCacheValida = false;
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[ControleNavioRealista] Falha ao preparar NavMeshAgent em {name}: {ex.Message}");
        }

        return AgenteProntoParaLeitura();
    }

    void SimularMotor()
    {
        // Aceleração Logarítmica / Inércia
        // Se acelerando:
        float taxa = 0f;
        if (Mathf.Abs(potenciaAlvo) > Mathf.Abs(potenciaAtual))
            taxa = 1.0f / tempoAceleracao; // Acelerando
        else if (Mathf.Abs(potenciaAlvo) < Mathf.Abs(potenciaAtual) && potenciaAlvo != 0)
            taxa = 1.0f / tempoParadaEmergencia; // Freando/Revertendo ativo
        else
        {
            // Proteção contra divisão por zero se o usuário botar 0 no inspector
            if (tempoDesaceleracao <= 0.01f)
                taxa = 1000f; // Para "instantaneamente" (motor, não o navio)
            else
                taxa = 1.0f / tempoDesaceleracao; // Coasting
        }

        potenciaAtual = Mathf.MoveTowards(potenciaAtual, potenciaAlvo, Time.deltaTime * taxa);

        // Crash Stop Vibration (se mudou bruscamente de sentido)
        if (Mathf.Sign(potenciaAlvo) != Mathf.Sign(potenciaAtual) && Mathf.Abs(potenciaAlvo) > 0.5f)
        {
            tempoVibracao = 0.5f; // Vibra por um tempo
        }
        else
        {
            tempoVibracao -= Time.deltaTime;
        }
    }

    void SimularFisicaMovimento()
    {
        if (rb != null && (!rb.isKinematic || rb.useGravity))
        {
            EstabilizarRigidbodyDaSimulacao();
        }

        float multiplicadorComando = controleUnidadeCache != null
            ? controleUnidadeCache.MultiplicadorVelocidadeComandoHud
            : 1f;
        float velocidadeMaximaOperacional = VelocidadeNavalGlobal.Aplicar(velocidadeMaxima) * multiplicadorComando;

        // VELOCIDADE PURA DE TRILHO (1 Eixo): Só existe movimento na mesma linha que a frente do navio aponta
        float velReal = velocidadeVetorial.magnitude;
        // Verifica se tá de ré (Dot Product < 0)
        if (Vector3.Dot(velocidadeVetorial, transform.forward) < 0f) velReal = -velReal;
        if (float.IsNaN(velReal)) velReal = 0f;

        // 1. Rotação (A curva arcada maravilhosa)
        // O navio precisa de velocidade fluindo no leme para girar.
        float velocidadeAbsoluta = Mathf.Abs(velReal);
        if (estaAncorado || estaDesligado || (!temDestino && velocidadeAbsoluta < 0.2f))
        {
            anguloLemeAtual = Mathf.MoveTowards(anguloLemeAtual, 0f, Time.deltaTime * velocidadeLeme * 3f);
        }
        else
        {
            float fluxoAgua = Mathf.Abs(velReal) + (Mathf.Abs(potenciaAtual) * 2f); 
            float eficienciaLeme = Mathf.Clamp01(fluxoAgua / 2.0f); 
            
            float sentidoMotor = velReal >= -0.1f ? 1f : -1f; // Retrocede a curva se der ré
            float giro = anguloLemeAtual * curvaMaximaGraus * eficienciaLeme * Time.deltaTime * sentidoMotor;
            
            transform.Rotate(0, giro, 0);
        }

        // 2. Aceleração (Sempre no eixo Z direcional)
        // Empurra para a potência desejada gradual
        float velocidadeAlvoReal = (potenciaAtual * velocidadeMaximaOperacional);
        
        // Aplica o acelerador hidráulico suave
        if (velReal < velocidadeAlvoReal)
            velReal += (velocidadeMaximaOperacional * Time.deltaTime / tempoAceleracao);
        else if (velReal > velocidadeAlvoReal)
            velReal -= (velocidadeMaximaOperacional * Time.deltaTime / tempoAceleracao);
            
        // Fricção para atrito e estacionamento
        float dragAtual = arrastoPassivo;
        if (!temDestino) dragAtual *= 4.0f; 
        velReal -= velReal * (Time.deltaTime * dragAtual); 
        
        // Limita a física
        velReal = Mathf.Clamp(velReal, -velocidadeMaximaOperacional * 0.4f, velocidadeMaximaOperacional);

        // O TRUQUE MESTRE: Sobrescreve TODO o vetor 3D forçando o navio a NUNCA patinar.
        // O navio vai rasgar a água feito um dardo, só vai pra onde o nariz rotacionar.
        velocidadeVetorial = transform.forward * velReal;

        agentNextPositionCheck(transform.position + velocidadeVetorial * Time.deltaTime);
    }
    
    void agentNextPositionCheck(Vector3 novaPos)
    {
        float nivelMar = ObterNivelMarCacheado();

        // A física pode apontar o casco para fora da polilinha entre dois
        // frames, especialmente quando ele ainda está terminando uma curva.
        // O A* já validou os waypoints; esta guarda valida também o segmento
        // efetivamente percorrido pelo casco antes de aplicar o transform.
        if (temDestino)
        {
            Vector3 origemPlano = transform.position;
            origemPlano.y = nivelMar;
            Vector3 proximaPosicaoPlano = novaPos;
            proximaPosicaoPlano.y = nivelMar;
            if (!NavalPlacementResolver.IsWaterSegment(
                    origemPlano,
                    proximaPosicaoPlano,
                    ResolverFolgaNavegacao()))
            {
                potenciaAlvo = 0f;
                velocidadeVetorial = Vector3.zero;
                TentarRecuperarRotaAposBloqueio(nivelMar);
                return;
            }

        }

        // 1. Defina a posição visual do GameObject (Barco/Submarino) na profundidade desejada
        // Soma o offset (configurado no inspector) com a profundidade interna
        float alturaFinal = profundidadeVisual + offsetAlturaAgua;

        Vector3 posVisual = new Vector3(novaPos.x, nivelMar + alturaFinal, novaPos.z);
        transform.position = posVisual;

        if (!ajusteInicialFlutuacaoVerificado)
        {
            ajusteInicialFlutuacaoVerificado = true;
            if (Mathf.Abs(offsetAlturaAgua) < 0.1f && TentarCorrigirFlutuacaoInicial(nivelMar))
            {
                alturaFinal = profundidadeVisual + offsetAlturaAgua;
                posVisual.y = nivelMar + alturaFinal;
                transform.position = posVisual;
            }
        }

        // 2. Informe ao NavMeshAgent que ele "virtualmente" está na superfície (NavMesh)
        if (agente != null && agente.enabled && agente.isOnNavMesh)
        {
            Vector3 posSimulacao = new Vector3(novaPos.x, nivelMar, novaPos.z);
            if (!poseAgenteCacheValida || (ultimaPosicaoAgenteAplicada - posSimulacao).sqrMagnitude > 0.0004f)
            {
                agente.nextPosition = posSimulacao;
                ultimaPosicaoAgenteAplicada = posSimulacao;
            }

            // Mantém o agente virtual no nível do mar sem reescrever a
            // propriedade nativa quando o valor não mudou.
            float baseOffset = nivelMar - posVisual.y;
            if (!poseAgenteCacheValida || Mathf.Abs(ultimoBaseOffsetAgente - baseOffset) > 0.01f)
            {
                agente.baseOffset = baseOffset;
                ultimoBaseOffsetAgente = baseOffset;
            }

            poseAgenteCacheValida = true;
        }
    }

    private void TentarRecuperarRotaAposBloqueio(float nivelMar)
    {
        if (Time.time < proximaTentativaRecuperacaoRota || !temDestino || rotaAguaAtual.Count == 0)
        {
            return;
        }

        proximaTentativaRecuperacaoRota = Time.time + 0.45f;
        Vector3 destinoFinal = rotaAguaAtual[rotaAguaAtual.Count - 1];
        destinoFinal.y = nivelMar;

        if (NavalPlacementResolver.TryBuildWaterRoute(
                transform.position,
                destinoFinal,
                ResolverFolgaNavegacao(),
                out List<Vector3> rotaRecuperada)
            && rotaRecuperada != null
            && rotaRecuperada.Count > 0)
        {
            rotaAguaAtual.Clear();
            rotaAguaAtual.AddRange(rotaRecuperada);
            indiceRotaAgua = 0;
            destinoAtual = rotaAguaAtual[0];
            manobraReAtiva = false;
            tempoRestanteManobraRe = 0f;
            return;
        }

        // Não mantenha uma rota impossível marcada como ativa. Patrulha e
        // seguir poderão emitir novamente a ordem no próximo intervalo.
        temDestino = false;
        rotaAguaAtual.Clear();
        indiceRotaAgua = 0;
        destinoAtual = Vector3.zero;
        manobraReAtiva = false;
        tempoRestanteManobraRe = 0f;
    }

    private float ObterNivelMarCacheado()
    {
        float agora = Time.unscaledTime;
        if (agora < proximaAtualizacaoNivelMar)
        {
            return nivelMarCache;
        }

        nivelMarCache = NavalPlacementResolver.ResolveSeaLevel();
        proximaAtualizacaoNivelMar = agora + 0.35f;
        return nivelMarCache;
    }

    bool TentarCorrigirFlutuacaoInicial(float nivelMar)
    {
        if (identidade != null && identidade.categoriaNavio == IdentidadeNaval.CategoriaNavio.Submarino)
        {
            return false;
        }

        Bounds cascoBounds;
        if (!TryGetBoundsDoCascoPrincipal(out cascoBounds))
        {
            return false;
        }

        float topoMinimo = nivelMar + Mathf.Max(0.35f, cascoBounds.size.y * 0.08f);
        if (cascoBounds.max.y >= topoMinimo)
        {
            return false;
        }

        float ajuste = topoMinimo - cascoBounds.max.y;
        if (ajuste <= 0.01f)
        {
            return false;
        }

        profundidadeVisual += ajuste;
        Debug.Log($"[ControleNavioRealista] Ajuste automático de flutuação em {name}: +{ajuste:F2}m.");
        return true;
    }

    bool TryGetBoundsDoCascoPrincipal(out Bounds cascoBounds)
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        cascoBounds = new Bounds(transform.position, Vector3.zero);

        bool encontrou = false;
        float melhorScore = 0f;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer rendererAtual = renderers[i];
            if (rendererAtual == null || !rendererAtual.enabled)
            {
                continue;
            }

            if (rendererAtual is ParticleSystemRenderer || rendererAtual is TrailRenderer)
            {
                continue;
            }

            Bounds boundsAtual = rendererAtual.bounds;
            float scoreAtual = boundsAtual.size.x * boundsAtual.size.y * boundsAtual.size.z;
            if (!encontrou || scoreAtual > melhorScore)
            {
                encontrou = true;
                melhorScore = scoreAtual;
                cascoBounds = boundsAtual;
            }
        }

        return encontrou;
    }

    private void GarantirFumacaChamine()
    {
        if (fumacaChamineAutomatica == null)
        {
            ParticleSystem[] particulas = GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < particulas.Length; i++)
            {
                ParticleSystem particula = particulas[i];
                if (particula == null) continue;

                string nome = particula.name.ToLowerInvariant();
                bool pareceChamine = nome.Contains("fumaca") || nome.Contains("fumaça")
                    || nome.Contains("smoke") || nome.Contains("chamine") || nome.Contains("chimney");
                bool pareceArmamento = nome.Contains("missel") || nome.Contains("missile")
                    || nome.Contains("torpedo") || nome.Contains("impact") || nome.Contains("explos");
                if (pareceChamine && !pareceArmamento)
                {
                    fumacaChamineAutomatica = particula;
                    break;
                }
            }
        }

        if (fumacaChamineAutomatica == null)
        {
            return;
        }

        var main = fumacaChamineAutomatica.main;
        main.playOnAwake = false;
        if (!fumacaChamineAutomatica.isPlaying)
        {
            fumacaChamineAutomatica.Play(true);
        }
    }

    void AtualizarEfeitosVisuais()
    {
        if (antenaRadar != null)
        {
            antenaRadar.Rotate(Vector3.up, velocidadeAntena * Time.deltaTime, Space.Self);
        }

        if (modelo3D == null) return;

        // Se estiver desligado (Economia de Energia / Stealth), corta efeitos
        if (estaDesligado)
        {
            if (bigodeiraProa && bigodeiraProa.isPlaying) bigodeiraProa.Stop();
            if (turbulenciaPopa && turbulenciaPopa.isPlaying) turbulenciaPopa.Stop();
            if (rastroEsteira) rastroEsteira.emitting = false;
            
            // Mantém apenas o balanço suave do mar (sem motor)
            float amplitudeBalancoMarOff = Mathf.Min(2f, Mathf.Abs(coeficienteAderna));
            float balancoMarOff = Mathf.Sin(Time.time * frequenciaOnda + offsetOnda) * amplitudeBalancoMarOff;
            float pitchOndaOff = Mathf.Cos(Time.time * (frequenciaOnda * 1.5f) + offsetOnda) * alturaOnda;
            
            Quaternion simulacaoOffsetOff = Quaternion.Euler(pitchOndaOff, 0, balancoMarOff);
            Quaternion rotacaoFinalOff = rotacaoInicialModelo * simulacaoOffsetOff;
            modelo3D.localRotation = Quaternion.Slerp(modelo3D.localRotation, rotacaoFinalOff, Time.deltaTime * 0.5f);
            AtualizarBalancoDosCreates();
            return;
        }

        float velocidadeReal = velocidadeVetorial.magnitude;
        float velocidadeReferencia = (float.IsNaN(velocidadeMaxima) || float.IsInfinity(velocidadeMaxima))
            ? 1f : Mathf.Max(0.1f, Mathf.Abs(velocidadeMaxima));
        float ratioVelocidade = Mathf.Clamp01(velocidadeReal / velocidadeReferencia);

        // 1. ROLL (Adernamento)
        // Curva pra esquerda (Leme < 0) -> Joga corpo pra direita (Roll > 0 ??? Não, Roll < 0 é direita em Unity Z?)
        // Vamos verificar: Z+ é frente. Rotação Z é Roll. Sentido anti-horário.
        // +Z rot = Tomba pra Esquerda. -Z rot = Tomba pra Direita.
        // Queremos: Curva Esquerda (Leme -) -> Tomba Direita (Roll -)
        // Logo: Sinais iguais.
        float rollAlvo = anguloLemeAtual * coeficienteAderna * ratioVelocidade * 5.0f; // *5 para escala visual
        
        // Adiciona balanço do mar (Passive Roll)
        float amplitudeBalancoMar = Mathf.Min(2f, Mathf.Abs(coeficienteAderna));
        float balancoMar = Mathf.Sin(Time.time * frequenciaOnda + offsetOnda) * amplitudeBalancoMar;
        
        // PITCH (Arfagem - Nariz sobe com velocidade)
        float pitchAlvo = -ratioVelocidade * 2.0f; // Nariz levanta levemente (ou desce dependendo do design, aqui levanta)
        // Com ondas
        float pitchOnda = Mathf.Cos(Time.time * (frequenciaOnda * 1.5f) + offsetOnda) * alturaOnda;
        
        // Aplica Rotação Suave
        Quaternion simulacaoOffset = Quaternion.Euler(pitchAlvo + pitchOnda, 0, rollAlvo + balancoMar);
        // Aplica o offset SOBRE a rotação inicial (Initial * Offset) para respeitar se o modelo veio virado do Blender (-90 no X)
        Quaternion rotacaoFinal = rotacaoInicialModelo * simulacaoOffset;
        
        modelo3D.localRotation = Quaternion.Slerp(modelo3D.localRotation, rotacaoFinal, Time.deltaTime * 1.0f); // Lento e majestoso
        AtualizarBalancoDosCreates();

        // 2. VIBRAÇÃO (Crash Stop)
        if (tempoVibracao > 0)
        {
            modelo3D.localPosition = posicaoInicialModelo + Random.insideUnitSphere * 0.05f; // Shake leve
        }
        else
        {
            modelo3D.localPosition = posicaoInicialModelo;
        }

        // 3. PARTICULAS
        // Rastro (Wake)
        if (rastroEsteira)
        {
            rastroEsteira.emitting = velocidadeReal > 2.0f; // Só emite se movendo bem
        }

        // Bigodeira (Bow Wave)
        if (bigodeiraProa)
        {
            var emission = bigodeiraProa.emission;
            if (velocidadeReal > 1.0f && potenciaAtual > 0)
            {
                emission.rateOverTime = ratioVelocidade * 50f; // Mais rápido = mais espuma
                if (!bigodeiraProa.isPlaying) bigodeiraProa.Play();
            }
            else
            {
                emission.rateOverTime = 0f;
                bigodeiraProa.Stop();
            }
        }

        // Turbulencia (Propeller)
        if (turbulenciaPopa)
        {
            var emission = turbulenciaPopa.emission;
            // Se acelerando forte, muita espuma
            bool acelerandoForte = (potenciaAtual > potenciaAlvo - 0.1f) && ratioVelocidade < 0.5f; 
            
            if (potenciaAtual != 0)
            {
                 emission.rateOverTime = (Mathf.Abs(potenciaAtual) * 30f) + (acelerandoForte ? 50f : 0f); // Cavitação extra na arrancada
                 if (!turbulenciaPopa.isPlaying) turbulenciaPopa.Play();
            }
            else
            {
                 emission.rateOverTime = 0f;
                 turbulenciaPopa.Stop();
            }
        }
    }

    private void InicializarGrupoCreatesOperacoes()
    {
        if (!aplicarBalancoAosCreates)
        {
            return;
        }

        if (grupoCreatesOperacoes == null)
        {
            grupoCreatesOperacoes = transform.Find("OperacoesAereasV2");
        }

        if (grupoCreatesOperacoes == null || grupoCreatesOperacoes == modelo3D)
        {
            return;
        }

        posicaoInicialGrupoCreates = grupoCreatesOperacoes.localPosition;
        rotacaoInicialGrupoCreates = grupoCreatesOperacoes.localRotation;
        grupoCreatesInicializado = true;
    }

    private void AtualizarBalancoDosCreates()
    {
        if (!aplicarBalancoAosCreates || !grupoCreatesInicializado || grupoCreatesOperacoes == null || modelo3D == null)
        {
            return;
        }

        // Usa o offset que realmente foi aplicado ao casco, incluindo a suavizacao.
        // Assim pouso, taxiamento, vagas, elevadores e catapultas acompanham o
        // navio sem alterar o transform raiz usado pela navegacao.
        Quaternion offsetBalanco = Quaternion.Inverse(rotacaoInicialModelo) * modelo3D.localRotation;
        grupoCreatesOperacoes.localPosition = offsetBalanco * posicaoInicialGrupoCreates;
        grupoCreatesOperacoes.localRotation = offsetBalanco * rotacaoInicialGrupoCreates;
    }

    void AtualizarAudio()
    {
        if (fonteAudio == null) return;

        // Regra de Desligamento
        if (estaDesligado)
        {
            if (fonteAudio.isPlaying)
            {
                fonteAudio.Stop();
            }
            return;
        }

        // Verifica estado de movimento (Velocidade ou Potência do Motor)
        // Se a potência for significativa (motor ligado) ou velocidade > 1, consideramos "em movimento"
        bool emMovimento = velocidadeVetorial.magnitude > 1.0f || Mathf.Abs(potenciaAtual) > 0.1f;
        AudioClip clipDesejado = emMovimento ? somMotorMovimento : somMotorParado;

        if (clipDesejado != null)
        {
            if (fonteAudio.clip != clipDesejado || !fonteAudio.isPlaying)
            {
                fonteAudio.clip = clipDesejado;
                fonteAudio.Play();
            }
            
            // Ajuste de Pitch dinâmico
            if (emMovimento)
            {
                float referencia = (float.IsNaN(velocidadeMaxima) || float.IsInfinity(velocidadeMaxima))
                    ? 1f : Mathf.Max(0.1f, Mathf.Abs(velocidadeMaxima));
                float proporcao = velocidadeVetorial.magnitude / referencia;
                if (float.IsNaN(proporcao) || float.IsInfinity(proporcao)) proporcao = 0f;
                fonteAudio.pitch = Mathf.Clamp(Mathf.Lerp(0.9f, 1.2f, Mathf.Clamp01(proporcao)), 0.1f, 3f);
            }
            else
                fonteAudio.pitch = 1.0f;
        }
    }
    
    // Método para integração com ControleUnidade
    public bool DefinirDestino(Vector3 destino)
    {
        return DefinirDestino(destino, null);
    }

    public bool DefinirDestino(Vector3 destino, string ordemExternaId)
    {
        ultimoMotivoRecusaDestino = string.Empty;
        // O diorama do menu reutiliza navios da campanha, mas não deve aceitar
        // ordens nem tentar preparar um NavMesh enquanto a partida ainda não
        // começou. A cena de campanha continua usando o fluxo normal abaixo.
        if (ehCenaDeMenuCache)
        {
            ultimoMotivoRecusaDestino = "partida ainda não começou; o navio está no diorama do menu";
            return false;
        }

        if (!CombustivelUnidade.PodeOperarObjeto(gameObject))
        {
            ultimoMotivoRecusaDestino = "sem combustível operacional";
            PararPorFaltaDeCombustivel();
            return false;
        }

        if (!TripulacaoUnidade.UnidadeEstaOperacional(gameObject))
        {
            ultimoMotivoRecusaDestino = "unidade inoperante (sem tripulação)";
            DefinirDesligado(true);
            return false;
        }

        if (!NavalPlacementResolver.IsWaterAtPosition(destino))
        {
            ultimoMotivoRecusaDestino = "destino fora da água navegável";
            Debug.LogWarning($"[ControleNavioRealista] Destino recusado para {name}: ponto fora da água ({destino.x:F0}, {destino.z:F0}).", this);
            return false;
        }

        if (temDestino && rotaAguaAtual.Count > 0
            && Vector3.Distance(rotaAguaAtual[rotaAguaAtual.Count - 1], destino) < 2f)
        {
            return true;
        }

        if (!NavalPlacementResolver.TryBuildWaterRoute(
                transform.position,
                destino,
                ResolverFolgaNavegacao(),
                out List<Vector3> rotaAgua))
        {
            ultimoMotivoRecusaDestino = "rota aquática bloqueada: não há corredor contínuo de água até o destino";
            Debug.LogWarning($"[ControleNavioRealista] Rota recusada para {name}: não existe corredor contínuo sobre água até ({destino.x:F0}, {destino.z:F0}).", this);
            return false;
        }

        CombustivelUnidade combustivel = GetComponent<CombustivelUnidade>();
        if (combustivel != null
            && !combustivel.PossuiAutonomiaParaRota(transform.position, rotaAgua, velocidadeMaxima))
        {
            ultimoMotivoRecusaDestino = "autonomia de combustível insuficiente para a rota aquática";
            Debug.LogWarning(
                $"[ControleNavioRealista] Destino recusado para {name}: autonomia de combustível insuficiente para a rota aquática.",
                this);
            return false;
        }

        if (controleUnidadeCache == null)
        {
            controleUnidadeCache = GetComponent<ControleUnidade>()
                ?? GetComponentInParent<ControleUnidade>();
        }

        ControleUnidade controleUnidade = controleUnidadeCache;
        bool ordemExternaAtiva = controleUnidade != null
            && !string.IsNullOrWhiteSpace(ordemExternaId)
            && controleUnidade.PossuiOrdemMovimentoAtiva
            && controleUnidade.OrdemMovimentoAtual != null
            && controleUnidade.OrdemMovimentoAtual.Id == ordemExternaId
            && controleUnidade.OrdemMovimentoAtual.Tipo == TipoOrdemMovimento.Naval;
        if (ordemExternaAtiva
            && Vector3.Distance(controleUnidade.OrdemMovimentoAtual.Destino, destino) > 0.01f)
        {
            controleUnidade.AtualizarOrdemMovimentoExterna(
                ordemExternaId,
                controleUnidade.OrdemMovimentoAtual.Dono,
                destino,
                TipoOrdemMovimento.Naval);
        }

        bool ordemCentralAtiva = ordemExternaAtiva || (controleUnidade != null
            && controleUnidade.PossuiOrdemMovimentoAtiva
            && controleUnidade.OrdemMovimentoAtual != null
            && controleUnidade.OrdemMovimentoAtual.Dono == nameof(ControleUnidade)
            && Vector3.Distance(controleUnidade.OrdemMovimentoAtual.Destino, destino) <= 0.01f);

        if (!ordemCentralAtiva && controleUnidade != null)
        {
            string idOrdem = string.IsNullOrWhiteSpace(ordemExternaId)
                ? controleUnidade.ObterOuCriarIdOrdemMovimento(
                    "naval",
                    destino,
                    TipoOrdemMovimento.Naval)
                : ordemExternaId;
            string donoOrdem = string.IsNullOrWhiteSpace(ordemExternaId)
                ? nameof(ControleNavioRealista)
                : nameof(ControleNavioRealista);
            if (!controleUnidade.RegistrarOrdemMovimentoExterna(
                    idOrdem,
                    donoOrdem,
                    destino,
                    TipoOrdemMovimento.Naval))
            {
                ultimoMotivoRecusaDestino = "o controlador central recusou registrar a rota naval";
                return false;
            }
        }

        rotaAguaAtual.Clear();
        rotaAguaAtual.AddRange(rotaAgua);
        indiceRotaAgua = 0;

        if (modoNavegacao == ModoNavegacaoNaval.NavMeshHibrida
            && TentarPrepararAgenteParaNavegacao())
        {
            float cooldown = InfraPerformanceGameplay.ResolverIntervalo(1.10f, estadoOtimizacao, true, true);
            // O primeiro comando de uma ordem/patrulha precisa sempre criar
            // um path. O cooldown só pode economizar replanejamentos quando
            // o agente ainda possui uma rota viva; antes, uma patrulha recém
            // criada era marcada como idempotente e acabava sem destino.
            bool possuiRotaNavMeshAtiva = temDestino
                && agente.isOnNavMesh
                && (agente.hasPath || agente.pathPending);
            if (!InfraPerformanceGameplay.DeveAplicarReplan(
                    destino,
                    ref ultimoDestinoAplicado,
                    ref proximoReplanDestino,
                    cooldown,
                    6f,
                    !possuiRotaNavMeshAtiva))
            {
                agente.isStopped = false;
                estaDesligado = false;
                tempoInatividade = 0f;
                return true;
            }

            // Guarda: se o destino é praticamente o mesmo e já temos um path ativo,
            // não interrompe a navegação (evita engasgamento durante patrulha).
            if (temDestino
                && Vector3.Distance(destinoAtual, destino) < 2f
                && agente.isOnNavMesh
                && (agente.hasPath || agente.pathPending))
            {
                return true;
            }

            destinoAtual = rotaAguaAtual[0];
            agente.isStopped = false;
            manobraReAtiva = false;
            tempoRestanteManobraRe = 0f;
            long inicioPath = InfraPerformanceGameplay.MarcarInicioMedicao();
            bool destinoAceito = agente.SetDestination(destinoAtual);
            temDestino = destinoAceito;

            if (!destinoAceito)
            {
                NavMeshHit hitDestino;
                int areaMask = agente.areaMask == 0 ? (1 << 3) : agente.areaMask;
                if (NavMesh.SamplePosition(destinoAtual, out hitDestino, RaioDestinoNavMesh, areaMask) && hitDestino.hit)
                {
                    destinoAceito = agente.SetDestination(hitDestino.position);
                    destinoAtual = hitDestino.position;
                    temDestino = destinoAceito;
                }
            }
            InfraPerformanceGameplay.RegistrarTempoDecorrido(CategoriaBudgetGameplay.Pathfinding, inicioPath);

            // Se receber uma ordem, acorda!
            estaDesligado = false;
            tempoInatividade = 0;
            // Se estiver em modo passivo, ele vai começar a contar o tempo de novo quando parar.
            if (!destinoAceito)
            {
                ultimoMotivoRecusaDestino = string.Empty;
                temDestino = destinoAtual != Vector3.zero;
                Debug.LogWarning($"[ControleNavioRealista] NavMesh rejeitou destino para {name} em {destino}; usando navegação aquática direta.");
            }

            if (temDestino) estaAncorado = false;
            return temDestino;
        }

        // Patrulhas navais não devem travar só porque a área de água não foi
        // bakeada. O destino fica guardado e o fallback acima conduz o casco.
        destinoAtual = rotaAguaAtual[0];
        temDestino = destinoAtual != Vector3.zero;
        manobraReAtiva = false;
        tempoRestanteManobraRe = 0f;
        estaDesligado = false;
        tempoInatividade = 0f;
        if (modoNavegacao == ModoNavegacaoNaval.NavMeshHibrida
            && Time.time >= proximoAvisoSemNavMesh)
        {
            Debug.LogWarning($"[ControleNavioRealista] NavMesh indisponível para {name}; usando navegação aquática direta.");
            proximoAvisoSemNavMesh = Time.time + 5f;
        }
        if (!temDestino)
        {
            ultimoMotivoRecusaDestino = "não foi possível iniciar a navegação aquática";
        }
        else
        {
            estaAncorado = false;
        }

        return temDestino;
    }

    public void PararPorFaltaDeCombustivel()
    {
        LimparNavegacao();
    }

    /// <summary>
    /// Parada Tática / Ancoragem: cessa imediatamente propulsão, zera o leme e imobiliza o navio,
    /// impedindo o giro sobre o próprio eixo após atingir o destino.
    /// </summary>
    public void AncorarOuPararTatico(bool ancorar)
    {
        estaAncorado = ancorar;
        LimparNavegacao();
        if (ancorar)
        {
            if (controleUnidadeCache == null)
            {
                controleUnidadeCache = GetComponentInParent<ControleUnidade>();
            }
            if (controleUnidadeCache != null)
            {
                controleUnidadeCache.LimparOrdensParaAncoragem();
            }
        }
    }

    internal void LimparNavegacao()
    {
        potenciaAlvo = 0f;
        potenciaAtual = 0f;
        anguloLemeAtual = 0f;
        velocidadeVetorial = Vector3.zero;
        temDestino = false;
        destinoAtual = Vector3.zero;
        rotaAguaAtual.Clear();
        indiceRotaAgua = 0;
        manobraReAtiva = false;
        tempoRestanteManobraRe = 0f;
        tempoAssistenciaSaida = 0f;
        destinoAssistenciaSaida = Vector3.zero;
        proximoReplanDestino = 0f;
        proximaTentativaRecuperacaoRota = 0f;
        ultimoDestinoAplicado = Vector3.zero;

        if (agente != null && agente.isActiveAndEnabled && agente.isOnNavMesh)
        {
            agente.ResetPath();
            agente.isStopped = true;
            agente.velocity = Vector3.zero;
        }

        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    /// <summary>
    /// Alterna o modo Desligar: suspende a simulação ativa, corta radares e propulsão.
    /// Ao religar, inicia um período de transição/aquecimento de ~2.5 segundos.
    /// </summary>
    public void DefinirDesligado(bool desligar)
    {
        if (estaDesligado && !desligar)
        {
            tempoInicioTransicaoEstado = Time.time;
        }

        estaDesligado = desligar;
        if (desligar)
        {
            tempoInicioTransicaoEstado = -1f;
            AncorarOuPararTatico(true);
        }
        else
        {
            estaAncorado = false;
            tempoInatividade = 0f;
        }
    }

    private float ResolverFolgaNavegacao()
    {
        float raio = agente != null ? agente.radius : 0f;
        return Mathf.Clamp(Mathf.Max(18f, raio * 1.8f), 18f, 60f);
    }

    private bool AvancarRotaAgua()
    {
        if (rotaAguaAtual.Count == 0 || indiceRotaAgua >= rotaAguaAtual.Count - 1)
        {
            rotaAguaAtual.Clear();
            indiceRotaAgua = 0;
            return false;
        }

        indiceRotaAgua++;
        destinoAtual = rotaAguaAtual[indiceRotaAgua];
        if (modoNavegacao == ModoNavegacaoNaval.NavMeshHibrida
            && agente != null && agente.enabled && agente.isOnNavMesh)
        {
            agente.isStopped = false;
            if (!agente.SetDestination(destinoAtual))
            {
                return false;
            }
        }

        temDestino = true;
        manobraReAtiva = false;
        tempoRestanteManobraRe = 0f;
        return true;
    }

    public void PrepararSaidaInicial(Vector3 destinoSaida, float duracaoAssistencia = 8f)
    {
        destinoAssistenciaSaida = destinoSaida;
        tempoAssistenciaSaida = Mathf.Max(tempoAssistenciaSaida, Mathf.Max(1.5f, duracaoAssistencia));

        Vector3 direcaoSaida = destinoSaida - transform.position;
        direcaoSaida.y = 0f;
        if (direcaoSaida.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.LookRotation(direcaoSaida.normalized, Vector3.up);
        }

        estaDesligado = false;
        tempoInatividade = 0f;
    }

    // === SISTEMA DE TORPEDOS ===

    public bool PodeLancarTorpedo()
    {
        return possuiTorpedos && torpedosDisponiveis > 0 && Time.time >= proximoLancamentoTorpedo && totalTubosValidos > 0;
    }

    public void DefinirModoCombateTorpedos(bool ativo)
    {
        modoCombateTorpedosAtivo = ativo && UnidadePermiteCombate();
        if (ativo)
        {
            proximaBuscaTorpedoAtivo = 0f;
        }
    }

    private bool UnidadePermiteCombate()
    {
        if (!TripulacaoUnidade.UnidadeEstaOperacional(gameObject))
        {
            return false;
        }

        ControleUnidade controle = GetComponentInParent<ControleUnidade>()
            ?? GetComponent<ControleUnidade>()
            ?? GetComponentInChildren<ControleUnidade>(true);
        return controle == null || controle.ModoCombateAtivo;
    }

    public void DefinirModoOperacao(ModoOperacao novoModo, bool logar = true)
    {
        modoOperacao = novoModo;
        modoCombateTorpedosAtivo = novoModo == ModoOperacao.Ativo;
        proximaBuscaTorpedoAtivo = 0f;

        if (logar)
        {
            Debug.Log($"[ControleNavioRealista] Modo alterado para {modoOperacao} em {name}.");
        }
    }

    public bool DefinirDestinoAtaqueLateral(Vector3 alvo, float deslocamentoLateral = 140f, float recuo = 70f)
    {
        if (!CombustivelUnidade.PodeOperarObjeto(gameObject))
        {
            PararPorFaltaDeCombustivel();
            return false;
        }

        DefinirModoCombateTorpedos(true);

        Vector3 direcaoParaAlvo = alvo - transform.position;
        direcaoParaAlvo.y = 0f;
        if (direcaoParaAlvo.sqrMagnitude < 0.01f)
        {
            direcaoParaAlvo = transform.forward;
        }
        direcaoParaAlvo.Normalize();

        Vector3 lateral = Vector3.Cross(Vector3.up, direcaoParaAlvo);
        lateral.y = 0f;
        if (lateral.sqrMagnitude < 0.01f)
        {
            lateral = transform.right;
            lateral.y = 0f;
        }
        if (lateral.sqrMagnitude < 0.01f)
        {
            lateral = Vector3.right;
        }
        lateral.Normalize();

        Vector3 destinoAtaque = alvo + (lateral * Mathf.Max(40f, deslocamentoLateral)) - (direcaoParaAlvo * Mathf.Max(0f, recuo));
        destinoAtaque.y = transform.position.y;
        return DefinirDestino(destinoAtaque);
    }

    public bool ModoCombateTorpedosAtivo()
    {
        return modoCombateTorpedosAtivo;
    }

    public bool TemSistemaTorpedosConfigurado()
    {
        return possuiTorpedos;
    }

    private void TentarAtaqueTorpedoModoAtivo()
    {
        if ((!torpedosNoModoAtivo && armamentoSelecionadoHud != ArmamentoHud.Torpedo)
            || !modoCombateTorpedosAtivo
            || modoOperacao != ModoOperacao.Ativo
            || !UnidadePermiteCombate()
            || Time.time < proximaBuscaTorpedoAtivo)
        {
            return;
        }

        proximaBuscaTorpedoAtivo = Time.time + Mathf.Max(0.15f, intervaloBuscaTorpedoAtivo);
        if (!PodeLancarTorpedo())
        {
            return;
        }

        Transform alvo = EncontrarAlvoNavalParaTorpedo();
        if (alvo != null)
        {
            LancarTorpedo(alvo.position, alvo);
        }
    }

    public bool TentarLancarTorpedoManual(Transform alvo, out string motivo)
    {
        motivo = string.Empty;
        if (armamentoSelecionadoHud != ArmamentoHud.Torpedo)
        {
            motivo = "torpedo do casco não selecionado na HUD";
            return false;
        }
        if (alvo == null || !EhAlvoNavalParaTorpedo(alvo))
        {
            motivo = "torpedo exige alvo naval ou submarino";
            return false;
        }
        Transform raiz = transform.root != null ? transform.root : transform;
        if (alvo == raiz || alvo.IsChildOf(raiz))
        {
            motivo = "alvo pertence à própria unidade";
            return false;
        }
        if (Vector3.Distance(transform.position, alvo.position) > Mathf.Max(1f, alcanceTorpedos))
        {
            motivo = "alvo fora do alcance do torpedo";
            return false;
        }
        if (!modoCombateTorpedosAtivo || !UnidadePermiteCombate())
        {
            motivo = "sistema de combate naval está passivo";
            return false;
        }
        if (!PodeLancarTorpedoEmAlvo(alvo.position))
        {
            motivo = "torpedo sem tubo, munição, em recarga ou fora do arco lateral";
            return false;
        }

        int antes = torpedosDisponiveis;
        LancarTorpedo(alvo.position, alvo);
        if (torpedosDisponiveis >= antes)
        {
            motivo = "lançamento do torpedo não foi concluído";
            return false;
        }
        return true;
    }

    private Transform EncontrarAlvoNavalParaTorpedo()
    {
        int meuTime = minhaIdentidade != null ? minhaIdentidade.teamID : 1;
        Transform melhorAlvo = null;
        float melhorDistanciaSqr = float.MaxValue;
        float alcanceSqr = alcanceTorpedos * alcanceTorpedos;

        int quantidade = Physics.OverlapSphereNonAlloc(transform.position, alcanceTorpedos, bufferAlvosTorpedo, Physics.AllLayers, QueryTriggerInteraction.Collide);
        for (int i = 0; i < quantidade; i++)
        {
            Collider col = bufferAlvosTorpedo[i];
            if (col != null)
            {
                AvaliarCandidatoTorpedo(col.transform, meuTime, alcanceSqr, ref melhorAlvo, ref melhorDistanciaSqr);
            }

            bufferAlvosTorpedo[i] = null;
        }

        RegistroEntidadesJogo.FillUnidades(unidadesRegistradasTorpedo);
        for (int i = 0; i < unidadesRegistradasTorpedo.Count; i++)
        {
            IdentidadeUnidade unidade = unidadesRegistradasTorpedo[i];
            if (unidade != null && unidade.gameObject.activeInHierarchy)
            {
                AvaliarCandidatoTorpedo(unidade.transform, meuTime, alcanceSqr, ref melhorAlvo, ref melhorDistanciaSqr);
            }
        }
        unidadesRegistradasTorpedo.Clear();

        return melhorAlvo;
    }

    private void AvaliarCandidatoTorpedo(Transform candidato, int meuTime, float alcanceSqr, ref Transform melhorAlvo, ref float melhorDistanciaSqr)
    {
        if (candidato == null)
        {
            return;
        }

        Transform minhaRaiz = transform.root != null ? transform.root : transform;
        if (candidato == minhaRaiz || candidato.IsChildOf(minhaRaiz))
        {
            return;
        }

        IdentidadeUnidade idAlvo = candidato.GetComponentInParent<IdentidadeUnidade>();
        if (idAlvo == null) idAlvo = candidato.GetComponentInChildren<IdentidadeUnidade>();
        if (idAlvo == null || idAlvo.teamID == 0 || idAlvo.teamID == meuTime)
        {
            return;
        }

        if (SistemaGovernoMundial.Instancia == null
            || !ContextoTerritorialDiplomatico.PodeDispararEmGuerra(meuTime, idAlvo))
        {
            return;
        }

        Transform alvoResolvido = ResolverRaizAlvoTorpedo(idAlvo.transform);
        if (alvoResolvido == null || alvoResolvido == minhaRaiz || alvoResolvido.IsChildOf(minhaRaiz))
        {
            return;
        }

        if (!EhAlvoNavalParaTorpedo(alvoResolvido))
        {
            return;
        }

        SistemaDeDanos danos = alvoResolvido.GetComponentInParent<SistemaDeDanos>();
        if (danos == null) danos = alvoResolvido.GetComponentInChildren<SistemaDeDanos>();
        if (danos != null)
        {
            if (danos.vidaAtual <= 0f)
            {
                return;
            }

            alvoResolvido = ResolverRaizAlvoTorpedo(danos.transform);
        }

        float distanciaSqr = (alvoResolvido.position - transform.position).sqrMagnitude;
        if (distanciaSqr > alcanceSqr || distanciaSqr >= melhorDistanciaSqr || !PodeLancarTorpedoEmAlvo(alvoResolvido.position))
        {
            return;
        }

        melhorAlvo = alvoResolvido;
        melhorDistanciaSqr = distanciaSqr;
    }

    private Transform ResolverRaizAlvoTorpedo(Transform candidato)
    {
        if (candidato == null)
        {
            return null;
        }

        ControleNavioRealista navio = candidato.GetComponentInParent<ControleNavioRealista>();
        if (navio == null) navio = candidato.GetComponentInChildren<ControleNavioRealista>();
        if (navio != null) return navio.transform;

        ControleSubmarino submarino = candidato.GetComponentInParent<ControleSubmarino>();
        if (submarino == null) submarino = candidato.GetComponentInChildren<ControleSubmarino>();
        if (submarino != null) return submarino.transform;

        SistemaDeDanos danos = candidato.GetComponentInParent<SistemaDeDanos>();
        if (danos == null) danos = candidato.GetComponentInChildren<SistemaDeDanos>();
        if (danos != null) return danos.transform;

        return candidato.root != null ? candidato.root : candidato;
    }

    private bool EhAlvoNavalParaTorpedo(Transform alvo)
    {
        if (alvo == null)
        {
            return false;
        }

        return alvo.GetComponentInParent<ControleNavioRealista>() != null
               || alvo.GetComponentInChildren<ControleNavioRealista>() != null
               || alvo.GetComponentInParent<ControleSubmarino>() != null
               || alvo.GetComponentInChildren<ControleSubmarino>() != null
               || TagSafe.Matches(alvo, "Navio")
               || TagSafe.Matches(alvo, "Submarino");
    }

    public bool PodeLancarTorpedoEmAlvo(Vector3 posicaoAlvo)
    {
        if (!PodeLancarTorpedo()) return false;

        // Verificar ângulo (navios só lançam torpedos nas laterais)
        Vector3 direcaoParaAlvo = posicaoAlvo - transform.position;
        direcaoParaAlvo.y = 0;
        float angulo = Vector3.Angle(transform.forward, direcaoParaAlvo);
        return angulo >= (90f - anguloMaximoLancamento) && angulo <= (90f + anguloMaximoLancamento);
    }

    public void LancarTorpedo(Vector3 alvo, Transform alvoT = null)
    {
        bool selecaoManualAutorizaDisparo = armamentoSelecionadoHud == ArmamentoHud.Torpedo && modoCombateTorpedosAtivo;
        if ((!modoCombateTorpedosAtivo || (modoOperacao != ModoOperacao.Ativo && !selecaoManualAutorizaDisparo))
            || !UnidadePermiteCombate())
        {
            Debug.Log($"[{name}] Lancamento de torpedo bloqueado: modo de combate passivo.", this);
            return;
        }

        if (!PodeLancarTorpedo())
        {
            Debug.Log($"[{name}] Torpedo nao pronto (cooldown ou sem municao).", this);
            return;
        }

        if (prefabTorpedo == null)
        {
            Debug.LogError($"[{name}] Prefab do torpedo nao configurado!", this);
            return;
        }

        // Verificar ângulo para lançamento
        if (!PodeLancarTorpedoEmAlvo(alvo))
        {
            Debug.Log($"[{name}] Alvo fora do arco de lançamento de torpedos (laterais).", this);
            return;
        }

        // Encontrar tubo livre
        for (int i = 0; i < tubosTorpedo.Length; i++)
        {
            if (tubosTorpedo[i] == null || tubosTorpedoUsados[i]) continue;

            Vector3 posicaoLancamento = tubosTorpedo[i].position;
            Quaternion rotacaoLancamento = tubosTorpedo[i].rotation;

            GameObject torpedo = PoolDeObjetosCombate.Spawn(prefabTorpedo, posicaoLancamento, rotacaoLancamento);
            Torpedo scriptTorpedo = torpedo.GetComponent<Torpedo>();
            if (scriptTorpedo != null)
            {
                scriptTorpedo.DefinirAlvo(alvoT);
                int meuTime = minhaIdentidade != null ? minhaIdentidade.teamID : -1;
                scriptTorpedo.DefinirLancador(transform, meuTime);

                // Registrar ameaça para sistemas de defesa
                MissileThreatTracker.RegistrarLancamento(torpedo, this, alvo, alvoT, scriptTorpedo.velocidade);
            }

            tubosTorpedoUsados[i] = true;
            torpedosDisponiveis--;
            proximoLancamentoTorpedo = Time.time + cooldownTorpedo;

            // Efeito visual/som de lançamento
            if (turbulenciaPopa != null)
            {
                turbulenciaPopa.Emit(20);
            }

            Debug.Log($"[{name}] Torpedo lancado do tubo {i + 1}! ({torpedosDisponiveis} restantes)", this);
            return;
        }

        Debug.LogWarning($"[{name}] Nenhum tubo de torpedo disponivel.", this);
    }

    public void RecarregarTorpedos()
    {
        if (!possuiTorpedos) return;

        for (int i = 0; i < tubosTorpedoUsados.Length; i++)
        {
            tubosTorpedoUsados[i] = false;
        }
        int maxTorpedos = totalTubosValidos * 2;
        torpedosDisponiveis = maxTorpedos;
        Debug.Log($"[{name}] Torpedos recarregados! {torpedosDisponiveis} disponiveis.", this);
    }

    // Gizmos para ver o vetor de movimento vs frente
    void OnDrawGizmos()
    {
        if(!Application.isPlaying) return;
        
        Gizmos.color = Color.green;
        Gizmos.DrawLine(transform.position, transform.position + transform.forward * 5f);
        
        Gizmos.color = Color.yellow; // Vector Drift
        Gizmos.DrawLine(transform.position, transform.position + velocidadeVetorial);
        
        if (AgenteProntoParaLeitura() && agente.hasPath)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawLine(transform.position, agente.steeringTarget);
        }
    }
}
