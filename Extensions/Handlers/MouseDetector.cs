using System;
using System.Configuration;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Extensions;

public class MouseDetector : IDisposable
{
	#region APIs

	[DllImport("gdi32")]
	private static extern uint GetPixel(IntPtr hDC, int XPos, int YPos);

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern bool GetCursorPos(out POINT pt);

	[DllImport("User32.dll", CharSet = CharSet.Auto)]
	private static extern IntPtr GetWindowDC(IntPtr hWnd);

	#endregion APIs

	// WinForms timers belong to the UI thread that started them.
	[ThreadStatic]
	private static CursorPoller currentPoller;

	private CursorPoller poller;

	private sealed class CursorPoller : IMessageFilter
	{
		private const int ActiveInterval = 10;
		private const int IdleInterval = 80;
		private const int IdleTicks = 100;
		private readonly Timer timer = new() { Interval = ActiveInterval };
		private readonly bool reduceIdlePolling;
		private Point previous;
		private int stationaryTicks;
		private event Action<Point> Moved;

		public CursorPoller()
		{
			timer.Tick += Tick;

			if (bool.TryParse(ConfigurationManager.AppSettings["Extensions.MouseDetector.ReduceIdlePolling"], out reduceIdlePolling) && reduceIdlePolling)
			{
				Application.AddMessageFilter(this);
			}
		}

		public void Add(Action<Point> handler)
		{
			Moved += handler;
			Wake();
			timer.Start();
		}

		public void Remove(Action<Point> handler)
		{
			Moved -= handler;

			if (Moved == null)
			{
				if (reduceIdlePolling)
				{
					Application.RemoveMessageFilter(this);
				}

				timer.Dispose();
				currentPoller = null;
			}
		}

		private void Wake()
		{
			stationaryTicks = 0;
			timer.Interval = ActiveInterval;
		}

		public bool PreFilterMessage(ref Message m)
		{
			// Restore normal tracking on client and non-client mouse movement.
			if (timer.Interval == IdleInterval && m.Msg is 0x0200 or 0x00A0)
			{
				Wake();
			}

			return false;
		}

		private void Tick(object sender, EventArgs e)
		{
			if (!GetCursorPos(out var p))
			{
				return;
			}

			var point = new Point(p.X, p.Y);

			if (reduceIdlePolling)
			{
				if (point != previous)
				{
					previous = point;
					Wake();
				}
				else if (stationaryTicks < IdleTicks && ++stationaryTicks == IdleTicks)
				{
					timer.Interval = IdleInterval;
				}
			}

			Moved?.Invoke(point);
		}
	}

	public delegate void MouseMoveDLG(object sender, Point p);

	public event MouseMoveDLG MouseMove;

	private Point lastPoint;

	public MouseDetector()
	{
		poller = currentPoller ??= new CursorPoller();
		poller.Add(OnPosition);
	}

	private void OnPosition(Point point)
	{
		if (point != lastPoint)
		{
			MouseMove?.Invoke(this, lastPoint = point);
		}
	}

	public void Dispose()
	{
		Dispose(true);
	}

	protected virtual void Dispose(bool disposing)
	{
		if (disposing)
		{
			poller?.Remove(OnPosition);
			poller = null;
			MouseMove = null;
			GC.SuppressFinalize(this);
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct POINT
	{
		public int X;
		public int Y;

		public POINT(int x, int y)
		{
			X = x;
			Y = y;
		}
	}
}