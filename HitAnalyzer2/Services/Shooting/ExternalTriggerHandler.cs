using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using System;

namespace HitAnalyzer2.Services.Shooting
{
    internal sealed class ExternalTriggerHandler
    {
        private bool _isPressed;

        internal ExternalTriggerHandler(Window window, Action onTrigger)
        {
            _onTrigger = onTrigger;
            window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
            window.AddHandler(InputElement.KeyUpEvent, OnKeyUp, RoutingStrategies.Tunnel);
            window.Deactivated += (_, _) => SetTriggerState(false);
        }

        private readonly Action _onTrigger;

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.T)
                SetTriggerState(true);
        }

        private void OnKeyUp(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.T)
                SetTriggerState(false);
        }

        private void SetTriggerState(bool isPressed)
        {
            if (_isPressed == isPressed)
                return;

            _isPressed = isPressed;
            if (isPressed)
                _onTrigger();
        }
    }
}
