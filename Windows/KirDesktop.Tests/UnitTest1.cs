using System.IO;
using System.Net.Sockets;
using System.Windows;
using KirDesktop.Models;
using KirDesktop.Networking;
using KirDesktop.Rendering;
using Xunit;

namespace KirDesktop.Tests;

public class FrameProtocolTests
{
    [Fact]
    public void BuildAndParsePacket_RoundTripsLengthAndValidatesJpeg()
    {
        byte[] fakeJpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0xFF, 0xD9];
        byte[] packet = FrameProtocol.BuildPacket(fakeJpeg);

        Assert.Equal(4 + fakeJpeg.Length, packet.Length);
        uint len = FrameProtocol.ParseFrameLength(packet.AsSpan(0, 4));
        Assert.Equal((uint)fakeJpeg.Length, len);
        Assert.True(FrameProtocol.IsValidFrameLength(len));
        Assert.True(FrameProtocol.IsValidJpeg(packet.AsSpan(4)));
    }

    [Theory]
    [InlineData(0u, false)]
    [InlineData(3u, false)]
    [InlineData(4u, true)]
    [InlineData(16u * 1024 * 1024, true)]
    [InlineData(16u * 1024 * 1024 + 1u, false)]
    public void IsValidFrameLength_EnforcesBounds(uint length, bool expected)
    {
        Assert.Equal(expected, FrameProtocol.IsValidFrameLength(length));
    }

    [Fact]
    public void IsValidJpeg_RejectsCorruptSignatures()
    {
        Assert.False(FrameProtocol.IsValidJpeg([0x00, 0xD8, 0xFF, 0xD9]));
        Assert.False(FrameProtocol.IsValidJpeg([0xFF, 0xD8, 0xFF, 0x00]));
        Assert.False(FrameProtocol.IsValidJpeg([0xFF, 0xD8]));
    }
}

public class ViewportMathTests
{
    [Fact]
    public void ComputeUniformImageRect_CentersLandscapeInPortraitContainer()
    {
        Rect rect = ViewportMath.ComputeUniformImageRect(1000, 1000, 1920, 1080);
        Assert.Equal(0, rect.X, 2);
        Assert.Equal(1000, rect.Width, 2);
        Assert.Equal(562.5, rect.Height, 2);
        Assert.Equal(218.75, rect.Y, 2);
    }

    [Fact]
    public void ToNormalized_MapsCenterAndClampsEdges()
    {
        var rect = new Rect(100, 50, 800, 400);
        Point center = ViewportMath.ToNormalized(new Point(500, 250), rect);
        Assert.Equal(0.5, center.X, 3);
        Assert.Equal(0.5, center.Y, 3);

        Point clamped = ViewportMath.ToNormalized(new Point(0, 1000), rect);
        Assert.Equal(0.0, clamped.X, 3);
        Assert.Equal(1.0, clamped.Y, 3);
    }
}

public class ProfileAndSettingsTests
{
    [Fact]
    public void ControlProfile_SaveAndLoad_RoundTrips()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"kir-profile-{Guid.NewGuid():N}.json");
        try
        {
            var profile = new ControlProfile();
            profile.Controls.Add(new ControlPoint("SCOPE", 0.92, 0.35, "action"));
            profile.Save(tempFile);

            var loaded = ControlProfile.Load(tempFile);
            Assert.Equal(profile.Controls.Count, loaded.Controls.Count);
            Assert.Contains(loaded.Controls, c => c.Label == "SCOPE" && Math.Abs(c.X - 0.92) < 0.001);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void AppSettings_SaveAndLoad_RoundTrips()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"kir-settings-{Guid.NewGuid():N}.json");
        try
        {
            var settings = new AppSettings
            {
                Port = 49123,
                ShowOverlay = false,
                OverlayOpacity = 0.65,
                AutoStartReceiver = true,
                SelectedAdapterAddress = "192.168.1.50"
            };
            settings.Save(tempFile);

            var loaded = AppSettings.Load(tempFile);
            Assert.Equal(49123, loaded.Port);
            Assert.False(loaded.ShowOverlay);
            Assert.Equal(0.65, loaded.OverlayOpacity, 2);
            Assert.True(loaded.AutoStartReceiver);
            Assert.Equal("192.168.1.50", loaded.SelectedAdapterAddress);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}

public class ScreenReceiverTests
{
    [Fact]
    public async Task Receiver_ReceivesValidJpegFrameOverTcp()
    {
        int port = 48951;
        using var receiver = new ScreenReceiver();
        var tcs = new TaskCompletionSource<byte[]>();
        receiver.FrameReady += bytes => tcs.TrySetResult(bytes);

        receiver.Start(port);

        byte[] fakeJpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x11, 0x22, 0x33, 0xFF, 0xD9];
        byte[] packet = FrameProtocol.BuildPacket(fakeJpeg);

        using (var client = new TcpClient())
        {
            await client.ConnectAsync("127.0.0.1", port);
            await client.GetStream().WriteAsync(packet);
            await client.GetStream().FlushAsync();

            byte[] received = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(fakeJpeg, received);
        }

        receiver.Stop();
    }
}
