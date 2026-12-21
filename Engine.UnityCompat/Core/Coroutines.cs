using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine;

/// <summary>Основа «ожиданий» внутри корутины: yield return new WaitForSeconds(1).</summary>
public class YieldInstruction
{
}

/// <summary>Подождать столько секунд игрового времени (учитывает Time.timeScale).</summary>
public sealed class WaitForSeconds : YieldInstruction
{
    internal readonly float Seconds;

    public WaitForSeconds(float seconds) => Seconds = seconds;
}

/// <summary>Подождать до конца кадра (здесь — до следующего кадра).</summary>
public sealed class WaitForEndOfFrame : YieldInstruction
{
}

/// <summary>Подождать шага физики (здесь — до следующего кадра).</summary>
public sealed class WaitForFixedUpdate : YieldInstruction
{
}

/// <summary>Своё ожидание: корутина стоит, пока keepWaiting == true (проверяется раз в кадр).</summary>
public abstract class CustomYieldInstruction : IEnumerator
{
    public abstract bool keepWaiting { get; }

    public object Current => null;

    public bool MoveNext() => keepWaiting;

    public virtual void Reset()
    {
    }
}

/// <summary>Подождать столько настоящих секунд (не зависит от Time.timeScale).</summary>
public sealed class WaitForSecondsRealtime : CustomYieldInstruction
{
    private float _waitUntil = -1f;

    public WaitForSecondsRealtime(float time) => waitTime = time;

    public float waitTime { get; set; }

    public override bool keepWaiting
    {
        get
        {
            if (_waitUntil < 0f)
                _waitUntil = Time.realtimeSinceStartup + waitTime;
            if (Time.realtimeSinceStartup < _waitUntil)
                return true;
            Reset();
            return false;
        }
    }

    public override void Reset() => _waitUntil = -1f;
}

/// <summary>Ждать, пока условие не станет true.</summary>
public sealed class WaitUntil : CustomYieldInstruction
{
    private readonly Func<bool> _predicate;

    public WaitUntil(Func<bool> predicate) => _predicate = predicate;

    public override bool keepWaiting => !_predicate();
}

/// <summary>Ждать, пока условие true.</summary>
public sealed class WaitWhile : CustomYieldInstruction
{
    private readonly Func<bool> _predicate;

    public WaitWhile(Func<bool> predicate) => _predicate = predicate;

    public override bool keepWaiting => _predicate();
}

/// <summary>
/// Запущенная корутина (результат StartCoroutine). Её можно остановить (StopCoroutine)
/// или дождаться из другой корутины: yield return StartCoroutine(...).
/// </summary>
public sealed class Coroutine : YieldInstruction
{
    private readonly Stack<IEnumerator> _stack = new();
    private object _wait;
    private float _resumeAt;
    private bool _stepping;

    internal Coroutine(MonoBehaviour owner, IEnumerator routine)
    {
        Owner = owner;
        Routine = routine;
        _stack.Push(routine);
    }

    internal MonoBehaviour Owner { get; }

    /// <summary>Перечислитель, с которого корутина началась (по нему работает StopCoroutine(IEnumerator)).</summary>
    internal IEnumerator Routine { get; }

    internal bool IsDone { get; private set; }

    /// <summary>Имя метода, если корутину запустили по имени (для StopCoroutine(string)).</summary>
    internal string MethodName { get; set; }

    /// <summary>Кадр, в котором корутину уже продвинули (чтобы новая не шагнула дважды за кадр).</summary>
    internal long LastStepFrame { get; set; } = -1;

    internal void Stop()
    {
        IsDone = true;
        _wait = null;
        if (!_stepping)
            DisposeStack();
    }

    private void DisposeStack()
    {
        while (_stack.TryPop(out var enumerator))
            DisposeEnumerator(enumerator);
    }

    private static void DisposeEnumerator(IEnumerator enumerator)
    {
        try { (enumerator as IDisposable)?.Dispose(); }
        catch (Exception exception) { Debug.LogException(exception); }
    }

    /// <summary>
    /// Продвинуть корутину, если её ожидание закончилось. Вложенные IEnumerator выполняются сразу,
    /// закончившийся вложенный передаёт управление родителю в том же кадре.
    /// </summary>
    internal void Step()
    {
        if (IsDone || _stepping)
            return;
        _stepping = true;
        try
        {
            if (IsReady())
                StepCore();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Stop();
        }
        finally
        {
            _stepping = false;
            if (IsDone) DisposeStack();
        }
    }

    private void StepCore()
    {
        _wait = null;
        while (_stack.Count > 0)
        {
            var enumerator = _stack.Peek();
            bool moved;
            try
            {
                using var profile = Engine.CpuProfiler.Scope(enumerator, "MoveNext", "Coroutine");
                moved = enumerator.MoveNext();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Stop();
                return;
            }
            if (IsDone)
                return; // корутину остановили изнутри (StopCoroutine / Destroy)
            if (!moved)
            {
                DisposeEnumerator(_stack.Pop());
                if (IsDone)
                    return;
                continue;
            }

            object current = enumerator.Current;
            switch (current)
            {
                case IEnumerator nested:
                    if (_stack.Any(item => ReferenceEquals(item, nested)))
                        throw new InvalidOperationException("Coroutine cannot yield an iterator already on its stack.");
                    _stack.Push(nested);
                    continue;
                case Coroutine other when other.IsDone:
                    continue;
                case WaitForSeconds wait:
                    _resumeAt = Time.time + wait.Seconds;
                    _wait = wait;
                    return;
                default:
                    _wait = current; // null, WaitForEndOfFrame, Coroutine... — до следующего кадра (или до конца другой корутины)
                    return;
            }
        }
        IsDone = true;
    }

    private bool IsReady() => _wait switch
    {
        null => true,
        WaitForSeconds => Time.time >= _resumeAt,
        Coroutine other => other.IsDone,
        _ => true,
    };
}
