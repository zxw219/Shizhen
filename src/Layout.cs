using System;
using System.Windows;

namespace Shizhen
{
    [Flags]
    internal enum Grip
    {
        None = 0, West = 1, East = 2, North = 4, South = 8, Move = 16
    }

    internal static class Layout
    {
        public static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(value, max));
        }

        public static Point Limit(Point p, Rect bounds)
        {
            return new Point(Clamp(p.X, bounds.Left, bounds.Right),
                             Clamp(p.Y, bounds.Top, bounds.Bottom));
        }

        public static Point Constrain(Tool tool, Point from, Point to, Rect bounds)
        {
            bool segment=tool==Tool.Arrow || tool==Tool.Line;
            if (tool!=Tool.Box && tool!=Tool.Oval && tool!=Tool.Spotlight && !segment) return to;
            Vector delta=to-from;
            int x=delta.X<0?-1:1, y=delta.Y<0?-1:1;
            double dx=Math.Abs(delta.X), dy=Math.Abs(delta.Y);
            if (segment)
            {
                // tan(22.5°) is the threshold between the axis and a diagonal.
                if (dy<=dx*.41421356) return new Point(to.X,from.Y);
                if (dx<=dy*.41421356) return new Point(from.X,to.Y);
            }
            double space=Math.Min(x<0?from.X-bounds.Left:bounds.Right-from.X,
                                  y<0?from.Y-bounds.Top:bounds.Bottom-from.Y);
            double side=Math.Min(space,segment?Math.Round((dx+dy)*.5):Math.Max(dx,dy));
            return from+new Vector(x*side,y*side);
        }

        public static Rect Move(Rect rect, Vector delta, Rect bounds)
        {
            rect.X = Clamp(rect.X + delta.X, bounds.Left, bounds.Right - rect.Width);
            rect.Y = Clamp(rect.Y + delta.Y, bounds.Top, bounds.Bottom - rect.Height);
            return rect;
        }

        public static Grip Hit(Rect rect, Point point, double radius)
        {
            if (rect.IsEmpty || !Rect.Inflate(rect, radius, radius).Contains(point))
                return Grip.None;

            Grip hit = Grip.None;
            double dx = Math.Abs(rect.Left - point.X);
            double ex = Math.Abs(rect.Right - point.X);
            double dy = Math.Abs(rect.Top - point.Y);
            double ey = Math.Abs(rect.Bottom - point.Y);
            // Keep the center of a tiny selection usable as a drag target.
            if (Math.Min(dx, ex) <= (rect.Contains(point) ? Math.Min(radius, rect.Width / 3) : radius))
                hit |= dx < ex ? Grip.West : Grip.East;
            if (Math.Min(dy, ey) <= (rect.Contains(point) ? Math.Min(radius, rect.Height / 3) : radius))
                hit |= dy < ey ? Grip.North : Grip.South;
            return hit == Grip.None ? Grip.Move : hit;
        }

        public static Rect Resize(Rect rect, Grip hit, Vector delta, Rect bounds)
        {
            if (hit == Grip.Move) return Move(rect, delta, bounds);
            double x = rect.Left, y = rect.Top, right = rect.Right, bottom = rect.Bottom;
            if ((hit & Grip.West) != 0) x = Clamp(x + delta.X, bounds.Left, right - 1);
            if ((hit & Grip.East) != 0) right = Clamp(right + delta.X, x + 1, bounds.Right);
            if ((hit & Grip.North) != 0) y = Clamp(y + delta.Y, bounds.Top, bottom - 1);
            if ((hit & Grip.South) != 0) bottom = Clamp(bottom + delta.Y, y + 1, bounds.Bottom);
            return new Rect(x, y, right - x, bottom - y);
        }

        // Work in the coordinates of the active display, including negative origins.
        public static Point Dock(Rect focus, Size bar, Rect display, double gap)
        {
            double x = Clamp(focus.Right - bar.Width, display.Left, display.Right - bar.Width);
            double y = focus.Bottom + gap;
            if (y + bar.Height > display.Bottom) y = focus.Top - gap - bar.Height;
            if (y < display.Top)
            {
                if (focus.Right + gap + bar.Width <= display.Right) x = focus.Right + gap;
                else if (focus.Left - gap - bar.Width >= display.Left) x = focus.Left - gap - bar.Width;
                // Full-height selection: leave as much of the subject unobscured as possible.
                y = display.Bottom-focus.Bottom >= focus.Top-display.Top ? display.Bottom-bar.Height : display.Top;
            }
            return new Point(x, Clamp(y, display.Top, display.Bottom - bar.Height));
        }
    }
}
