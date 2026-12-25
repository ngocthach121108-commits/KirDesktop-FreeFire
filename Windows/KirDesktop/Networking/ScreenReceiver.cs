using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

namespace KirDesktop.Networking;

public sealed class ScreenReceiver : IDisposable
{
    private TcpListener? _listener;
    private TcpClient? _currentClient;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;
    private Task? _consumerTask;
    private Channel<byte[]>? _frameChannel;
    private int _activeClientFlag;
    private long _droppedFrames;
    private long _bytesInWindow;

    public bool IsRunning => _cts is not null;

    public event Action<byte[]>? FrameReady;
    public event Action<string>? ClientConnected;
    public event Action? ClientDisconnected;
    public event Action<string>? LogMessage;
    public event Action<string>? FatalError;

    public long TotalDroppedFrames => Interlocked.Read(ref _droppedFrames);

    public long ConsumeWindowBytes() => Interlocked.Exchange(ref _bytesInWindow, 0);

    public void Start(int port)
    {
        if (_cts is not null) return;

        var cts = new CancellationTokenSource();
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start(8);

        _cts = cts;
        _listener = listener;
        Interlocked.Exchange(ref _droppedFrames, 0);
        Interlocked.Exchange(ref _bytesInWindow, 0);

        _frameChannel = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = true
        });

        _consumerTask = Task.Run(() => ConsumeFramesAsync(_frameChannel.Reader, cts.Token));
        _acceptTask = Task.Run(() => AcceptLoopAsync(listener, cts.Token));
        LogMessage?.Invoke($"Receiver listening on 0.0.0.0:{port}.");
    }

    public void Stop()
    {
        var cts = _cts;
        _cts = null;
        if (cts is null) return;

        try { cts.Cancel(); } catch (ObjectDisposedException) { }
        try { _listener?.Stop(); } catch { }
        _listener = null;

        try { _currentClient?.Dispose(); } catch { }
        _currentClient = null;

        _frameChannel?.Writer.TryComplete();
        cts.Dispose();
        LogMessage?.Invoke("Receiver stopped.");
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(token); }
                catch (OperationCanceledException) { break; }
                catch (SocketException) when (token.IsCancellationRequested) { break; }
                catch (ObjectDisposedException) { break; }

                if (Interlocked.CompareExchange(ref _activeClientFlag, 1, 0) != 0)
                {
                    LogMessage?.Invoke("Rejected a second broadcaster; only one stream is supported at a time.");
                    client.Dispose();
                    continue;
                }

                _currentClient = client;
                _ = HandleClientAsync(client, token);
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            FatalError?.Invoke(ex.Message);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken token)
    {
        string remote = client.Client.RemoteEndPoint?.ToString() ?? "iPhone";
        try
        {
            client.NoDelay = true;
            client.ReceiveBufferSize = 1024 * 1024;

            using (client)
            using (NetworkStream stream = client.GetStream())
            {
                ClientConnected?.Invoke(remote);
                LogMessage?.Invoke("iPhone connected: " + remote);

                byte[] header = new byte[FrameProtocol.HeaderBytes];
                while (!token.IsCancellationRequested)
                {
                    if (!await FrameProtocol.ReadExactAsync(stream, header, token)) break;

                    uint frameLength = FrameProtocol.ParseFrameLength(header);
                    if (!FrameProtocol.IsValidFrameLength(frameLength))
                    {
                        LogMessage?.Invoke($"Dropped stream: invalid frame length ({frameLength} bytes).");
                        break;
                    }

                    byte[] jpeg = new byte[(int)frameLength];
                    if (!await FrameProtocol.ReadExactAsync(stream, jpeg, token)) break;

                    if (!FrameProtocol.IsValidJpeg(jpeg))
                    {
                        LogMessage?.Invoke("Dropped malformed frame: JPEG signature not found.");
                        continue;
                    }

                    Interlocked.Add(ref _bytesInWindow, FrameProtocol.HeaderBytes + frameLength);

                    if (_frameChannel is not null)
                    {
                        // If a previous unread frame is waiting in the capacity-1 channel, DropOldest evicts it.
                        if (_frameChannel.Reader.Count > 0)
                            Interlocked.Increment(ref _droppedFrames);

                        _frameChannel.Writer.TryWrite(jpeg);
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (IOException ex) when (!token.IsCancellationRequested) { LogMessage?.Invoke("Stream closed: " + ex.Message); }
        catch (SocketException ex) when (!token.IsCancellationRequested) { LogMessage?.Invoke("Network stream error: " + ex.Message); }
        catch (Exception ex) when (!token.IsCancellationRequested) { LogMessage?.Invoke("Frame receiver error: " + ex.Message); }
        finally
        {
            _currentClient = null;
            Interlocked.Exchange(ref _activeClientFlag, 0);
            ClientDisconnected?.Invoke();
            LogMessage?.Invoke("iPhone disconnected.");
        }
    }

    private async Task ConsumeFramesAsync(ChannelReader<byte[]> reader, CancellationToken token)
    {
        try
        {
            await foreach (byte[] jpeg in reader.ReadAllAsync(token))
            {
                FrameReady?.Invoke(jpeg);
            }
        }
        catch (OperationCanceledException) { }
    }

    public void Dispose() => Stop();
}
