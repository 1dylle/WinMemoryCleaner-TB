using System;
using System.Drawing;

namespace WinMemoryCleaner
{
    internal sealed class TrayClickTracker
    {
        private int? _firstTime;
        private Point _firstPosition;

        public bool Register(int time, Point position, int doubleClickTime, Size doubleClickSize)
        {
            if (_firstTime.HasValue &&
                unchecked((uint)(time - _firstTime.Value)) <= doubleClickTime &&
                Math.Abs(position.X - _firstPosition.X) <= doubleClickSize.Width / 2 &&
                Math.Abs(position.Y - _firstPosition.Y) <= doubleClickSize.Height / 2)
            {
                Reset();
                return true;
            }

            _firstTime = time;
            _firstPosition = position;
            return false;
        }

        public void Reset()
        {
            _firstTime = null;
        }
    }
}
