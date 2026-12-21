using System;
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

	private sealed class CursorPoller
	{
		private readonly Timer timer = new() { Interval = 10 };
		private event Action<Point> Moved;

		public CursorPoller()
		{
			timer.Tick += Tick;
		}

		public void Add(Action<Point> handler)
		{
			Moved += handler;
			timer.Start();
		}

		public void Remove(Action<Point> handler)
		{
			Moved -= handler;

			if (Moved == null)
			{
				timer.Dispose();
				currentPoller = null;
			}
		}

		private void Tick(object sender, EventArgs e)
		{
			if (GetCursorPos(out var p))
			{
				Moved?.Invoke(new Point(p.X, p.Y));
			}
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