using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;

using Timer = System.Timers.Timer;

namespace Extensions;

public enum ConnectionState { Connected, Disconnected, Connecting }

public delegate void ConnectionEventHandler(ConnectionState newState);

public static class ConnectionHandler
{
	public static event ConnectionEventHandler ConnectionChanged;

	public static event ConnectionEventHandler Connected;

	private static Timer checkTimer;

	public static bool IsConnected => state == ConnectionState.Connected;

	private static ConnectionState state = ConnectionState.Connecting;
	private static string ipAddress;
	private static string host;
	private static double timer;
	private static bool useHttpsFallback;

	private static readonly string[] _dnsIps = new[]
	{
		"1.1.1.1",
		"8.8.8.8",
		"8.8.4.4",
		"208.67.222.222",
		"208.67.220.220"
	};

	public static ConnectionState State
	{
		get => state;
		private set
		{
			if (value != state)
			{
				state = value;
				ConnectionChanged?.Invoke(value);
			}
		}
	}

	public static string IpAddress => ipAddress ??= new WebClient().DownloadString("http://icanhazip.com").Trim();

	public static bool AssumeInternetConnectivity { get; set; }

	public static void Start()
	{
		Start(_dnsIps[0], 15000, true);
	}

	public static void Start(string host, double timer)
	{
		Start(host, timer, false);
	}

	private static void Start(string host, double timer, bool useHttpsFallback)
	{
		ConnectionHandler.useHttpsFallback = useHttpsFallback;
		ConnectionHandler.host = host;
		ConnectionHandler.timer = timer;

		checkTimer?.Dispose();

		checkTimer = new Timer(timer) { AutoReset = false };

		checkTimer.Elapsed += (s, e) => GetConnectionState();

#if SIMPLE
		Task.Run(GetConnectionState);
#else
		new BackgroundAction("Checking Internet connection", GetConnectionState) { CanNotBeStopped = true }.Run();
#endif
	}

	private static void GetConnectionState()
	{
		if (AssumeInternetConnectivity || CrossIO.CurrentPlatform == Platform.MacOSX)
		{
			State = ConnectionState.Connected;

			// Keep checking the preference so turning it off resumes detection.
			if (CrossIO.CurrentPlatform != Platform.MacOSX)
			{
				checkTimer.Interval = timer;
				checkTimer.Start();
			}

			return;
		}

		try
		{
			if (State == ConnectionState.Disconnected)
			{
				State = ConnectionState.Connecting;
			}

			if (CanPing() || (useHttpsFallback && CanReachWeb()))
			{
				State = ConnectionState.Connected;

				Connected?.Invoke(state);
				Connected = null;
			}
			else
			{
				State = ConnectionState.Disconnected;
			}
		}
		catch
		{
			State = ConnectionState.Disconnected;
		}

		if (State == ConnectionState.Disconnected)
		{
			host = _dnsIps.Next(host, true);
		}

		checkTimer.Interval = IsConnected ? timer : 2500;
		checkTimer.Start();
	}

	private static bool CanPing()
	{
		try
		{
			using var ping = new Ping();

			return ping.Send(host, 4000, new byte[32]).Status == IPStatus.Success;
		}
		catch (Exception ex) when (ex is PingException or SocketException or NotSupportedException)
		{
			return false;
		}
	}

	// Some runtimes deny ICMP even when HTTPS works. Use the default resolver's
	// web endpoint only for the general check, never for a caller-supplied host.
	private static bool CanReachWeb()
	{
		var request = (HttpWebRequest)WebRequest.Create("https://one.one.one.one/");
		request.Method = "HEAD";
		request.AllowAutoRedirect = false;
		request.Timeout = 3000;
		request.ReadWriteTimeout = 3000;

		try
		{
			using var response = (HttpWebResponse)request.GetResponse();

			return (int)response.StatusCode is >= 200 and < 400;
		}
		catch (WebException ex)
		{
			ex.Response?.Dispose();
			return false;
		}
	}

	public static bool CheckConnection()
	{
		checkTimer.Stop();

		GetConnectionState();

		return IsConnected;
	}

	public static bool WhenConnected(ExtensionClass.action action)
	{
		if (State == ConnectionState.Connected)
		{
			action();

			return true;
		}

		Connected += (s) => action();

		return false;
	}

#if NET47
	public static async Task<bool> WhenConnected(Func<Task> task)
	{
		if (State == ConnectionState.Connected)
		{
			await task();

			return true;
		}

		Connected += async (s) => await task();

		return State == ConnectionState.Connected;
	}
#endif
}