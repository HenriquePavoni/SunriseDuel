using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

/// <summary>
/// A conexao de rede local entre os dois pistoleiros.
///
/// Sem pacote nenhum: usa os sockets do proprio .NET.
///   - TCP na porta 7777 carrega as mensagens do duelo (uma linha de texto por mensagem).
///   - UDP na porta 7778 serve so para o convidado achar o anfitriao sozinho na rede,
///     sem precisar digitar IP.
///
/// Os sockets rodam em threads separadas; tudo o que chega vai para uma fila e e
/// entregue ao jogo no Update, ja na thread principal da Unity.
///
/// Vive entre as cenas (DontDestroyOnLoad): a conexao feita no menu continua na arena.
/// </summary>
public class NetLink : MonoBehaviour
{
    public const int GamePort = 7777;
    public const int DiscoveryPort = 7778;
    const string DiscoverAsk = "SUNRISE_DUEL_PROCURA";
    const string DiscoverReply = "SUNRISE_DUEL_AQUI";

    public static NetLink Instance { get; private set; }

    /// <summary>Existe uma partida em rede em andamento (conectada ou ainda conectando).</summary>
    public static bool Active => Instance != null && (Instance.IsConnected || Instance.IsHosting);

    public bool IsHost { get; private set; }
    public bool IsHosting { get; private set; }     // anfitriao esperando ou jogando
    public bool IsConnected => connected;
    public string LastError { get; private set; } = "";

    /// <summary>Chamado na thread principal quando chega uma linha do outro lado.</summary>
    public event Action<string> MessageReceived;
    public event Action Connected;
    public event Action Disconnected;

    /// <summary>Anfitrioes achados na rede: IP -> nome do computador.</summary>
    public readonly Dictionary<string, string> FoundHosts = new Dictionary<string, string>();
    readonly Dictionary<string, float> foundAt = new Dictionary<string, float>();

    // ---- estado compartilhado com as threads ----
    readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
    readonly ConcurrentQueue<Action> mainThread = new ConcurrentQueue<Action>();
    readonly object sendLock = new object();

    TcpListener listener;
    TcpClient client;
    NetworkStream stream;
    UdpClient discoveryResponder;
    UdpClient discoverySeeker;
    volatile bool connected;
    volatile bool shuttingDown;
    volatile int generation;   // muda a cada Shutdown: threads de uma conexao antiga se calam
    float nextProbe;

    // ------------------------------------------------------------------
    // Acesso
    // ------------------------------------------------------------------

    public static NetLink Ensure()
    {
        if (Instance != null) return Instance;
        GameObject go = new GameObject("NetLink");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<NetLink>();
        return Instance;
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        // sem isso, a janela que perde o foco congela e a outra fica esperando para sempre
        Application.runInBackground = true;
    }

    void OnDestroy()
    {
        if (Instance == this) { Shutdown(); Instance = null; }
    }

    void OnApplicationQuit() { Shutdown(); }

    // ------------------------------------------------------------------
    // Anfitriao
    // ------------------------------------------------------------------

    /// <summary>Abre a porta 7777 e espera um convidado. Tambem responde a procura na rede.</summary>
    public bool Host()
    {
        Shutdown();
        shuttingDown = false;
        LastError = "";
        try
        {
            listener = new TcpListener(IPAddress.Any, GamePort);
            listener.Start(1);
        }
        catch (Exception e)
        {
            LastError = "Não consegui abrir a porta " + GamePort + ". Outro jogo já está hospedando neste PC? (" + e.Message + ")";
            listener = null;
            return false;
        }

        IsHost = true;
        IsHosting = true;

        Thread accept = new Thread(AcceptLoop) { IsBackground = true, Name = "SunriseDuel Accept" };
        accept.Start();

        try
        {
            discoveryResponder = new UdpClient();
            discoveryResponder.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            discoveryResponder.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
            IgnoreConnReset(discoveryResponder);
            Thread respond = new Thread(RespondLoop) { IsBackground = true, Name = "SunriseDuel Discovery" };
            respond.Start();
        }
        catch (Exception e)
        {
            // sem a procura automatica o jogo funciona igual: o convidado digita o IP
            Debug.LogWarning("Sunrise Duel: procura automática indisponível (" + e.Message + ")");
            discoveryResponder = null;
        }
        return true;
    }

    void AcceptLoop()
    {
        int gen = generation;
        TcpListener waiting = listener;
        try
        {
            TcpClient incoming = waiting.AcceptTcpClient();
            if (gen != generation) { incoming.Close(); return; }
            // um duelo e de dois: depois do primeiro convidado, a porta fecha
            try { waiting.Stop(); } catch { }
            Attach(incoming, gen);
        }
        catch (Exception e)
        {
            if (gen == generation) mainThread.Enqueue(() => LastError = "Erro esperando o oponente: " + e.Message);
        }
    }

    void RespondLoop()
    {
        UdpClient udp = discoveryResponder;
        int gen = generation;
        string reply = DiscoverReply + "|" + SafeMachineName();
        byte[] replyBytes = Encoding.UTF8.GetBytes(reply);
        while (gen == generation && udp != null)
        {
            try
            {
                IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = udp.Receive(ref from);
                if (connected) continue;   // ja tem duelo: nao anuncia mais
                if (Encoding.UTF8.GetString(data) == DiscoverAsk)
                    udp.Send(replyBytes, replyBytes.Length, from);
            }
            catch (ObjectDisposedException) { return; }
            catch (Exception)
            {
                if (gen != generation) return;
                Thread.Sleep(50);   // erro passageiro: tenta de novo sem travar a CPU
            }
        }
    }

    // ------------------------------------------------------------------
    // Convidado
    // ------------------------------------------------------------------

    /// <summary>Tenta conectar no anfitriao. O resultado chega pelos eventos Connected ou LastError.</summary>
    public void Join(string address)
    {
        Shutdown();
        shuttingDown = false;
        LastError = "";
        IsHost = false;
        IsHosting = false;

        string target = (address ?? "").Trim();
        int gen = generation;
        Thread join = new Thread(() => JoinWorker(target, gen)) { IsBackground = true, Name = "SunriseDuel Join" };
        join.Start();
    }

    void JoinWorker(string address, int gen)
    {
        TcpClient tcp = new TcpClient();
        try
        {
            IAsyncResult attempt = tcp.BeginConnect(address, GamePort, null, null);
            if (!attempt.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(5)))
            {
                tcp.Close();
                mainThread.Enqueue(() =>
                {
                    LastError = "Ninguém respondeu em " + address + ". Confira o IP, se o anfitrião clicou em Hospedar e o firewall.";
                });
                return;
            }
            tcp.EndConnect(attempt);
            if (gen != generation) { tcp.Close(); return; }
            Attach(tcp, gen);
        }
        catch (Exception e)
        {
            try { tcp.Close(); } catch { }
            if (gen == generation)
                mainThread.Enqueue(() => LastError = "Não consegui conectar em " + address + ": " + e.Message);
        }
    }

    /// <summary>Manda um "tem alguém aí?" para a rede inteira. As respostas enchem FoundHosts.</summary>
    public void StartSeeking()
    {
        if (discoverySeeker != null) return;
        try
        {
            discoverySeeker = new UdpClient(0) { EnableBroadcast = true };
            IgnoreConnReset(discoverySeeker);
            Thread listen = new Thread(SeekLoop) { IsBackground = true, Name = "SunriseDuel Seek" };
            listen.Start();
            nextProbe = 0f;
        }
        catch (Exception e)
        {
            Debug.LogWarning("Sunrise Duel: não deu para procurar partidas (" + e.Message + ")");
            discoverySeeker = null;
        }
    }

    public void StopSeeking()
    {
        UdpClient udp = discoverySeeker;
        discoverySeeker = null;
        if (udp != null) { try { udp.Close(); } catch { } }
    }

    void SeekLoop()
    {
        UdpClient udp = discoverySeeker;
        while (udp != null && discoverySeeker == udp)
        {
            try
            {
                IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = udp.Receive(ref from);
                string text = Encoding.UTF8.GetString(data);
                if (!text.StartsWith(DiscoverReply)) continue;
                string[] parts = text.Split('|');
                string name = parts.Length > 1 ? parts[1] : "?";
                string ip = from.Address.ToString();
                mainThread.Enqueue(() =>
                {
                    FoundHosts[ip] = name;
                    foundAt[ip] = Time.unscaledTime;
                });
            }
            catch (ObjectDisposedException) { return; }
            catch (Exception)
            {
                if (discoverySeeker != udp) return;   // socket fechado
                Thread.Sleep(50);
            }
        }
    }

    void Probe()
    {
        UdpClient udp = discoverySeeker;
        if (udp == null) return;
        byte[] ask = Encoding.UTF8.GetBytes(DiscoverAsk);
        try { udp.Send(ask, ask.Length, new IPEndPoint(IPAddress.Broadcast, DiscoveryPort)); } catch { }
        // broadcast nem sempre sai por todas as placas de rede; manda tambem para cada sub-rede
        foreach (IPAddress subnet in BroadcastAddresses())
        {
            try { udp.Send(ask, ask.Length, new IPEndPoint(subnet, DiscoveryPort)); } catch { }
        }
        // e para o proprio PC, para testar com duas janelas
        try { udp.Send(ask, ask.Length, new IPEndPoint(IPAddress.Loopback, DiscoveryPort)); } catch { }
    }

    // ------------------------------------------------------------------
    // Conexao estabelecida
    // ------------------------------------------------------------------

    void Attach(TcpClient tcp, int gen)
    {
        tcp.NoDelay = true;   // mensagens pequenas saem na hora, sem esperar juntar
        client = tcp;
        stream = tcp.GetStream();
        connected = true;

        NetworkStream mine = stream;
        Thread read = new Thread(() => ReadLoop(mine, gen)) { IsBackground = true, Name = "SunriseDuel Read" };
        read.Start();

        mainThread.Enqueue(() => { if (Connected != null) Connected(); });
    }

    void ReadLoop(NetworkStream source, int gen)
    {
        try
        {
            using (StreamReader reader = new StreamReader(source, new UTF8Encoding(false)))
            {
                while (gen == generation)
                {
                    string line = reader.ReadLine();
                    if (line == null) break;   // o outro lado fechou
                    if (line.Length > 0 && gen == generation) inbox.Enqueue(line);
                }
            }
        }
        catch
        {
            // conexao caiu
        }

        if (gen == generation)
        {
            connected = false;
            mainThread.Enqueue(() =>
            {
                IsHosting = false;
                if (Disconnected != null) Disconnected();
            });
        }
    }

    public void Send(string line)
    {
        if (!connected || stream == null) return;
        byte[] data = Encoding.UTF8.GetBytes(line + "\n");
        try
        {
            lock (sendLock) { stream.Write(data, 0, data.Length); }
        }
        catch
        {
            // ReadLoop percebe a queda e avisa o jogo
        }
    }

    void Update()
    {
        while (mainThread.TryDequeue(out Action action)) action();

        // so entrega mensagens quando alguem esta ouvindo; senao elas esperam na fila
        if (MessageReceived != null)
        {
            while (inbox.TryDequeue(out string line))
            {
                MessageReceived(line);
                if (MessageReceived == null) break;
            }
        }

        if (discoverySeeker != null)
        {
            if (Time.unscaledTime >= nextProbe)
            {
                nextProbe = Time.unscaledTime + 1f;
                Probe();
            }

            // quem parou de responder sai da lista
            List<string> stale = null;
            foreach (KeyValuePair<string, float> pair in foundAt)
                if (Time.unscaledTime - pair.Value > 3.5f) (stale ??= new List<string>()).Add(pair.Key);
            if (stale != null)
                foreach (string ip in stale) { foundAt.Remove(ip); FoundHosts.Remove(ip); }
        }
    }

    /// <summary>Fecha tudo: conexao, porta de espera e procura.</summary>
    public void Shutdown()
    {
        generation++;
        shuttingDown = true;
        connected = false;
        IsHosting = false;

        StopSeeking();
        try { if (listener != null) listener.Stop(); } catch { }
        listener = null;
        try { if (discoveryResponder != null) discoveryResponder.Close(); } catch { }
        discoveryResponder = null;
        try { if (stream != null) stream.Close(); } catch { }
        stream = null;
        try { if (client != null) client.Close(); } catch { }
        client = null;

        while (inbox.TryDequeue(out _)) { }
        FoundHosts.Clear();
        foundAt.Clear();
    }

    // ------------------------------------------------------------------
    // Utilidades
    // ------------------------------------------------------------------

    /// <summary>Os IPs locais deste PC (IPv4), para o anfitriao mostrar na tela.</summary>
    public static List<string> LocalAddresses()
    {
        List<string> result = new List<string>();
        try
        {
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
                {
                    if (info.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    string ip = info.Address.ToString();
                    if (ip.StartsWith("169.254.")) continue;   // endereco "sem rede" do Windows
                    if (!result.Contains(ip)) result.Add(ip);
                }
            }
        }
        catch { }

        if (result.Count == 0)
        {
            try
            {
                foreach (IPAddress ip in Dns.GetHostAddresses(Dns.GetHostName()))
                    if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                        result.Add(ip.ToString());
            }
            catch { }
        }
        return result;
    }

    static List<IPAddress> BroadcastAddresses()
    {
        List<IPAddress> result = new List<IPAddress>();
        try
        {
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
                {
                    if (info.Address.AddressFamily != AddressFamily.InterNetwork || info.IPv4Mask == null) continue;
                    byte[] ip = info.Address.GetAddressBytes();
                    byte[] mask = info.IPv4Mask.GetAddressBytes();
                    if (mask.Length != 4) continue;
                    byte[] broadcast = new byte[4];
                    for (int i = 0; i < 4; i++) broadcast[i] = (byte)(ip[i] | ~mask[i]);
                    result.Add(new IPAddress(broadcast));
                }
            }
        }
        catch { }
        return result;
    }

    /// <summary>
    /// No Windows, um UDP que manda pacote para uma porta fechada recebe um erro
    /// na proxima leitura (WSAECONNRESET). Isso desliga esse comportamento.
    /// </summary>
    static void IgnoreConnReset(UdpClient udp)
    {
        const int SIO_UDP_CONNRESET = -1744830452;
        try { udp.Client.IOControl(SIO_UDP_CONNRESET, new byte[] { 0 }, null); }
        catch { /* fora do Windows nao existe e nao faz falta */ }
    }

    static string SafeMachineName()
    {
        try { return Environment.MachineName.Replace("|", "-"); }
        catch { return "Pistoleiro"; }
    }
}
