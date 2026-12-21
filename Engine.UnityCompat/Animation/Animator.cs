using System;
using System.Collections.Generic;
using System.Text;

namespace UnityEngine;

public enum AnimatorControllerParameterType
{
    Float = 1,
    Int = 3,
    Bool = 4,
    Trigger = 9,
}

/// <summary>Условие перехода.</summary>
public enum AnimatorConditionMode
{
    If = 1,
    IfNot = 2,
    Greater = 3,
    Less = 4,
    Equals = 6,
    NotEqual = 7,
}

public enum AnimatorUpdateMode
{
    Normal = 0,
    AnimatePhysics = 1,
    UnscaledTime = 2,
}

public enum AnimatorCullingMode
{
    AlwaysAnimate = 0,
    CullUpdateTransforms = 1,
    CullCompletely = 2,
}

/// <summary>Параметр контроллера (Float, Int, Bool, Trigger).</summary>
public class AnimatorControllerParameter
{
    public string name { get; set; } = "";
    public AnimatorControllerParameterType type { get; set; }
    public float defaultFloat { get; set; }
    public int defaultInt { get; set; }
    public bool defaultBool { get; set; }
    public int nameHash => Animator.StringToHash(name);
}

/// <summary>Условие перехода: параметр, режим, порог.</summary>
public struct AnimatorCondition
{
    public AnimatorConditionMode mode { get; set; }
    public string parameter { get; set; }
    public float threshold { get; set; }
}

/// <summary>Основа контроллеров анимации.</summary>
public class RuntimeAnimatorController : Object
{
    public virtual AnimationClip[] animationClips => Array.Empty<AnimationClip>();
}

/// <summary>
/// Контроллер Animator, собранный кодом (контроллеры .controller из Unity не читаются). API как у UnityEditor.Animations:
/// <code>
/// var controller = new AnimatorController();
/// controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
/// var idle = controller.AddMotion(idleClip);       // первое состояние — начальное
/// var run = controller.AddMotion(runClip);
/// idle.AddTransition(run).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
/// run.AddTransition(idle).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
/// animator.runtimeAnimatorController = controller;
/// </code>
/// </summary>
public sealed class AnimatorController : RuntimeAnimatorController
{
    private readonly List<AnimatorControllerParameter> _parameters = new();

    public AnimatorController()
    {
        name = "Animator Controller";
        layers = new[] { new AnimatorControllerLayer { name = "Base Layer", stateMachine = new AnimatorStateMachine() } };
    }

    /// <summary>Слои (здесь работает только первый).</summary>
    public AnimatorControllerLayer[] layers { get; set; }

    public AnimatorStateMachine stateMachine => layers[0].stateMachine;

    public AnimatorControllerParameter[] parameters
    {
        get => _parameters.ToArray();
        set
        {
            _parameters.Clear();
            if (value is not null)
                _parameters.AddRange(value);
        }
    }

    public override AnimationClip[] animationClips
    {
        get
        {
            var clips = new List<AnimationClip>();
            foreach (var state in stateMachine.States)
            {
                if (state.motion is AnimationClip clip && !clips.Contains(clip))
                    clips.Add(clip);
            }
            return clips.ToArray();
        }
    }

    public void AddParameter(string name, AnimatorControllerParameterType type) =>
        _parameters.Add(new AnimatorControllerParameter { name = name, type = type });

    public void AddParameter(AnimatorControllerParameter parameter)
    {
        if (parameter is not null)
            _parameters.Add(parameter);
    }

    public void RemoveParameter(int index) => _parameters.RemoveAt(index);

    /// <summary>Состояние с клипом (имя — имя клипа). Первое добавленное — начальное.</summary>
    public AnimatorState AddMotion(Motion motion) => AddMotion(motion, 0);

    public AnimatorState AddMotion(Motion motion, int layerIndex)
    {
        var state = stateMachine.AddState(motion?.name ?? "New State");
        state.motion = motion;
        return state;
    }

    /// <summary>Пустое состояние (клип — через state.motion).</summary>
    public AnimatorState AddState(string name) => stateMachine.AddState(name);

    /// <summary>Переход «из любого состояния» (Any State).</summary>
    public AnimatorStateTransition AddAnyStateTransition(AnimatorState destinationState) =>
        stateMachine.AddAnyStateTransition(destinationState);

    internal AnimatorControllerParameter FindParameter(string name) => _parameters.Find(p => p.name == name);

    internal IReadOnlyList<AnimatorControllerParameter> ParameterList => _parameters;
}

public class AnimatorControllerLayer
{
    public string name { get; set; } = "Base Layer";
    public AnimatorStateMachine stateMachine { get; set; }
    public float defaultWeight { get; set; } = 1f;
}

/// <summary>Состояния и переходы слоя.</summary>
public sealed class AnimatorStateMachine
{
    private readonly List<AnimatorState> _states = new();
    private readonly List<AnimatorStateTransition> _anyStateTransitions = new();

    public string name { get; set; } = "Base Layer";

    /// <summary>Начальное состояние (по умолчанию — первое добавленное).</summary>
    public AnimatorState defaultState { get; set; }

    public AnimatorState[] states => _states.ToArray();

    public AnimatorStateTransition[] anyStateTransitions => _anyStateTransitions.ToArray();

    public AnimatorState AddState(string name)
    {
        var state = new AnimatorState { name = name };
        _states.Add(state);
        defaultState ??= state;
        return state;
    }

    public AnimatorState AddState(string name, Vector3 position) => AddState(name);

    public void RemoveState(AnimatorState state)
    {
        _states.Remove(state);
        if (ReferenceEquals(defaultState, state))
            defaultState = _states.Count > 0 ? _states[0] : null;
    }

    public AnimatorStateTransition AddAnyStateTransition(AnimatorState destinationState)
    {
        var transition = new AnimatorStateTransition { destinationState = destinationState };
        _anyStateTransitions.Add(transition);
        return transition;
    }

    internal IReadOnlyList<AnimatorState> States => _states;

    internal IReadOnlyList<AnimatorStateTransition> AnyStateTransitions => _anyStateTransitions;

    internal AnimatorState Find(int hash)
    {
        foreach (var state in _states)
        {
            if (state.nameHash == hash || Animator.StringToHash("Base Layer." + state.name) == hash)
                return state;
        }
        return null;
    }
}

/// <summary>Состояние: клип (motion), скорость, переходы.</summary>
public sealed class AnimatorState
{
    private readonly List<AnimatorStateTransition> _transitions = new();

    public string name { get; set; } = "New State";

    public int nameHash => Animator.StringToHash(name);

    public Motion motion { get; set; }

    public float speed { get; set; } = 1f;

    public string tag { get; set; } = "";

    public bool writeDefaultValues { get; set; } = true;

    public AnimatorStateTransition[] transitions => _transitions.ToArray();

    /// <summary>Переход в другое состояние (без времени выхода — сразу по условиям).</summary>
    public AnimatorStateTransition AddTransition(AnimatorState destinationState)
    {
        var transition = new AnimatorStateTransition { destinationState = destinationState };
        _transitions.Add(transition);
        return transition;
    }

    /// <summary>defaultExitTime = true — переход не раньше 75% клипа (как в Unity по умолчанию).</summary>
    public AnimatorStateTransition AddTransition(AnimatorState destinationState, bool defaultExitTime)
    {
        var transition = AddTransition(destinationState);
        if (defaultExitTime)
        {
            transition.hasExitTime = true;
            transition.exitTime = 0.75f;
        }
        return transition;
    }

    public void RemoveTransition(AnimatorStateTransition transition) => _transitions.Remove(transition);

    internal IReadOnlyList<AnimatorStateTransition> TransitionList => _transitions;
}

/// <summary>Переход: куда, условия, время выхода. duration здесь не используется — переходы мгновенные.</summary>
public sealed class AnimatorStateTransition
{
    private readonly List<AnimatorCondition> _conditions = new();

    public AnimatorState destinationState { get; set; }

    public bool hasExitTime { get; set; }

    /// <summary>Доля клипа (0..1, для зацикленных — внутри текущего круга), после которой можно переходить.</summary>
    public float exitTime { get; set; } = 0.75f;

    public float duration { get; set; } = 0.25f;

    public bool hasFixedDuration { get; set; } = true;

    public float offset { get; set; }

    public bool canTransitionToSelf { get; set; } = true;

    public AnimatorCondition[] conditions => _conditions.ToArray();

    public AnimatorStateTransition AddCondition(AnimatorConditionMode mode, float threshold, string parameter)
    {
        _conditions.Add(new AnimatorCondition { mode = mode, threshold = threshold, parameter = parameter });
        return this;
    }

    public void RemoveCondition(AnimatorCondition condition) => _conditions.Remove(condition);

    internal IReadOnlyList<AnimatorCondition> ConditionList => _conditions;
}

/// <summary>Сведения о текущем состоянии Animator.</summary>
public struct AnimatorStateInfo
{
    internal AnimatorStateInfo(AnimatorState state, float time, float length, bool loop, float speed)
    {
        shortNameHash = state?.nameHash ?? 0;
        fullPathHash = state is null ? 0 : Animator.StringToHash("Base Layer." + state.name);
        tagHash = state is null ? 0 : Animator.StringToHash(state.tag);
        this.length = length;
        normalizedTime = length > 0f ? time / length : 0f;
        this.loop = loop;
        this.speed = speed;
        speedMultiplier = 1f;
    }

    public int shortNameHash { get; }
    public int fullPathHash { get; }
    public int nameHash => fullPathHash;
    public int tagHash { get; }

    /// <summary>Сколько клипа прошло: 0..1 за круг, у зацикленных растёт дальше (1.5 — второй круг, середина).</summary>
    public float normalizedTime { get; }
    public float length { get; }
    public bool loop { get; }
    public float speed { get; }
    public float speedMultiplier { get; }

    public bool IsName(string name)
    {
        int hash = Animator.StringToHash(name);
        return hash == shortNameHash || hash == fullPathHash;
    }

    public bool IsTag(string tag) => Animator.StringToHash(tag) == tagHash;
}

/// <summary>Клип текущего состояния.</summary>
public struct AnimatorClipInfo
{
    public AnimationClip clip { get; internal set; }
    public float weight { get; internal set; }
}

/// <summary>
/// Animator как в Unity: параметры (SetFloat/SetBool/SetInteger/SetTrigger), переходы по условиям, Play/CrossFade,
/// GetCurrentAnimatorStateInfo. Контроллер собирается кодом (AnimatorController). Один слой, переходы мгновенные.
/// Работает после Update скриптов (в LateUpdate), как в Unity.
/// </summary>
public sealed class Animator : Behaviour
{
    private static readonly Dictionary<string, int> s_hashes = new(StringComparer.Ordinal);
    private static readonly uint[] s_crc = BuildCrc();

    [NonSerialized] private readonly Dictionary<int, float> _values = new();
    [NonSerialized] private readonly HashSet<int> _triggers = new();
    [NonSerialized] private readonly Dictionary<AnimationClip, ClipPlayer> _players = new();
    [NonSerialized] private AnimatorState _state;
    [NonSerialized] private float _time;
    [NonSerialized] private bool _initialized;
    private RuntimeAnimatorController _controller;

    /// <summary>Контроллер (AnimatorController, собранный кодом).</summary>
    public RuntimeAnimatorController runtimeAnimatorController
    {
        get => _controller;
        set
        {
            _controller = value;
            Rebind();
        }
    }

    public float speed { get; set; } = 1f;

    public AnimatorUpdateMode updateMode { get; set; } = AnimatorUpdateMode.Normal;

    public AnimatorCullingMode cullingMode { get; set; }

    public bool applyRootMotion { get; set; }

    public bool keepAnimatorStateOnDisable { get; set; }

    public bool isInitialized => _initialized;

    public bool hasBoundPlayables => _controller is not null;

    public int layerCount => 1;

    public AnimatorControllerParameter[] parameters => Controller?.parameters ?? Array.Empty<AnimatorControllerParameter>();

    public int parameterCount => Controller?.ParameterList.Count ?? 0;

    private AnimatorController Controller => _controller as AnimatorController;

    // ---------- Параметры ----------

    /// <summary>Число для имени (тот же, что у Unity по смыслу: одинаковые имена — одинаковые числа).</summary>
    public static int StringToHash(string name)
    {
        name ??= "";
        lock (s_hashes)
        {
            if (s_hashes.TryGetValue(name, out int cached))
                return cached;
            uint crc = 0xFFFFFFFFu;
            foreach (byte b in Encoding.UTF8.GetBytes(name))
                crc = s_crc[(crc ^ b) & 0xFF] ^ (crc >> 8);
            int hash = unchecked((int)(crc ^ 0xFFFFFFFFu));
            s_hashes[name] = hash;
            return hash;
        }
    }

    public void SetFloat(string name, float value) => SetFloat(StringToHash(name), value);
    public void SetFloat(int id, float value) => _values[id] = value;
    public void SetFloat(string name, float value, float dampTime, float deltaTime) => SetFloat(name, value);
    public float GetFloat(string name) => GetFloat(StringToHash(name));
    public float GetFloat(int id) => Value(id);

    public void SetInteger(string name, int value) => SetInteger(StringToHash(name), value);
    public void SetInteger(int id, int value) => _values[id] = value;
    public int GetInteger(string name) => GetInteger(StringToHash(name));
    public int GetInteger(int id) => (int)Value(id);

    public void SetBool(string name, bool value) => SetBool(StringToHash(name), value);
    public void SetBool(int id, bool value) => _values[id] = value ? 1f : 0f;
    public bool GetBool(string name) => GetBool(StringToHash(name));
    public bool GetBool(int id) => Value(id) > 0.5f;

    /// <summary>Триггер: срабатывает в ближайшем переходе с этим условием и сбрасывается.</summary>
    public void SetTrigger(string name) => SetTrigger(StringToHash(name));
    public void SetTrigger(int id) => _triggers.Add(id);
    public void ResetTrigger(string name) => ResetTrigger(StringToHash(name));
    public void ResetTrigger(int id) => _triggers.Remove(id);

    public bool IsParameterControlledByCurve(string name)
    {
        EnsureState();
        return HasCurve(_state, name) || HasCurve(_next, name);
    }

    private static bool HasCurve(AnimatorState state, string name) =>
        state?.motion is AnimationClip clip && clip.Curves.Exists(c =>
            c.Type == typeof(Animator) && c.Path.Length == 0 && c.Property == name);

    private void SampleParameters(AnimatorState state, float time, float weight)
    {
        if (state?.motion is not AnimationClip clip)
            return;
        if (clip.isLooping)
            time = ClipPlayer.WrapTime(clip, time, WrapMode.Loop);
        foreach (var binding in clip.Curves)
            if (binding.Type == typeof(Animator) && binding.Path.Length == 0)
                SetFloat(binding.Property, Mathf.Lerp(GetFloat(binding.Property), binding.Curve.Evaluate(time), weight));
    }

    // ---------- Состояния ----------

    /// <summary>Перейти в состояние сразу. normalizedTime — откуда начать (0..1).</summary>
    public void Play(string stateName, int layer = -1, float normalizedTime = float.NegativeInfinity) =>
        Play(StringToHash(stateName), layer, normalizedTime);

    public void Play(int stateNameHash, int layer = -1, float normalizedTime = float.NegativeInfinity)
    {
        var state = Controller?.stateMachine.Find(stateNameHash);
        if (state is null)
        {
            Debug.LogWarning("Animator.Play: такого состояния нет в контроллере.");
            return;
        }
        bool restart = !float.IsNegativeInfinity(normalizedTime) || !ReferenceEquals(state, _state);
        if (!restart)
            return;
        Enter(state, float.IsNegativeInfinity(normalizedTime) ? 0f : normalizedTime);
    }

    public void PlayInFixedTime(string stateName, int layer = -1, float fixedTime = float.NegativeInfinity)
    {
        var state = Controller?.stateMachine.Find(StringToHash(stateName));
        if (state is null)
            return;
        float length = Length(state);
        Enter(state, float.IsNegativeInfinity(fixedTime) || length <= 0f ? 0f : fixedTime / length);
    }

    [NonSerialized] private AnimatorState _next;
    [NonSerialized] private float _nextTime, _duration, _elapsed;

    public void CrossFade(string stateName, float normalizedTransitionDuration, int layer = -1, float normalizedTimeOffset = float.NegativeInfinity) =>
        CrossFade(StringToHash(stateName), normalizedTransitionDuration, layer, normalizedTimeOffset);

    public void CrossFade(int stateHashName, float normalizedTransitionDuration, int layer = -1, float normalizedTimeOffset = float.NegativeInfinity)
    {
        EnsureState();
        BeginTransition(Controller?.stateMachine.Find(stateHashName), normalizedTransitionDuration * Length(_state),
            float.IsNegativeInfinity(normalizedTimeOffset) ? 0f : normalizedTimeOffset);
    }

    public void CrossFadeInFixedTime(string stateName, float fixedTransitionDuration, int layer = -1, float fixedTimeOffset = 0f)
    {
        EnsureState();
        var target = Controller?.stateMachine.Find(StringToHash(stateName));
        BeginTransition(target, fixedTransitionDuration, Length(target) > 0 ? fixedTimeOffset / Length(target) : 0f);
    }

    private void BeginTransition(AnimatorState target, float seconds, float offset)
    {
        if (target is null)
            return;
        if (seconds <= 0 || _state is null)
        {
            Enter(target, offset);
            return;
        }
        _next = target;
        _nextTime = offset * Length(target);
        _elapsed = 0;
        _duration = seconds;
    }

    public AnimatorStateInfo GetCurrentAnimatorStateInfo(int layerIndex)
    {
        EnsureState();
        return new AnimatorStateInfo(_state, _time, Length(_state), IsLooping(_state), _state?.speed ?? 1f);
    }

    public AnimatorStateInfo GetNextAnimatorStateInfo(int layerIndex) =>
        IsInTransition(layerIndex) ? new AnimatorStateInfo(_next, _nextTime, Length(_next), IsLooping(_next), _next.speed) : default;

    public bool IsInTransition(int layerIndex) => layerIndex == 0 && _next != null;

    public AnimatorClipInfo[] GetCurrentAnimatorClipInfo(int layerIndex)
    {
        EnsureState();
        return _state?.motion is AnimationClip clip
            ? new[] { new AnimatorClipInfo { clip = clip, weight = 1f } }
            : Array.Empty<AnimatorClipInfo>();
    }

    public int GetCurrentAnimatorClipInfoCount(int layerIndex) => _state?.motion is AnimationClip ? 1 : 0;

    public bool HasState(int layerIndex, int stateID) => Controller?.stateMachine.Find(stateID) is not null;

    public string GetLayerName(int layerIndex) => "Base Layer";

    public int GetLayerIndex(string layerName) => layerName == "Base Layer" ? 0 : -1;

    public float GetLayerWeight(int layerIndex) => 1f;

    public void SetLayerWeight(int layerIndex, float weight)
    {
    }

    /// <summary>Сбросить: параметры по умолчанию, начальное состояние.</summary>
    public void Rebind()
    {
        _values.Clear();
        _triggers.Clear();
        _players.Clear();
        _next = null;
        _state = null;
        _time = 0f;
        _initialized = false;
        if (Controller is { } controller)
        {
            foreach (var parameter in controller.ParameterList)
            {
                _values[parameter.nameHash] = parameter.type switch
                {
                    AnimatorControllerParameterType.Float => parameter.defaultFloat,
                    AnimatorControllerParameterType.Int => parameter.defaultInt,
                    AnimatorControllerParameterType.Bool => parameter.defaultBool ? 1f : 0f,
                    _ => 0f,
                };
            }
        }
    }

    /// <summary>Продвинуть анимацию вручную на deltaTime секунд.</summary>
    public new void Update(float deltaTime) => Step(deltaTime);

    // ---------- Кадр ----------

    protected internal override void LateUpdate(float dt)
    {
        if (!enabled)
            return;
        float delta = updateMode == AnimatorUpdateMode.UnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        Step(delta);
    }

    internal static void ClearRegistry()
    {
        lock (s_hashes)
            s_hashes.Clear();
    }

    private void Step(float deltaTime)
    {
        if (Controller is null)
            return;
        EnsureState();
        if (_state is null)
            return;

        // Переходы: сначала «из любого состояния», потом из текущего.
        if (_next is null)
        {
            if (!TryBegin(Controller.stateMachine.AnyStateTransitions))
                TryBegin(_state.TransitionList);
        }
        if (_next != null)
        {
            _elapsed += Math.Abs(deltaTime * speed);
            _nextTime += deltaTime * speed * _next.speed;
            if (_elapsed >= _duration)
            {
                _state = _next;
                _next = null;
                _time = _nextTime - deltaTime * speed * _state.speed;
            }
        }

        var state = _state;
        var player = Player(state);
        float length = Length(state);
        float previous = _time;
        _time += deltaTime * speed * state.speed;
        SampleParameters(state, _time, 1f);
        if (_next != null)
            SampleParameters(_next, _nextTime, _elapsed / _duration);
        if (player is null)
            return;
        bool loops = IsLooping(state);
        Animation.FireEvents(player, previous, _time, length, loops, null);
        if (!ReferenceEquals(_state, state))
            return; // событие клипа переключило состояние
        player.Sample(loops ? ClipPlayer.WrapTime(player.Clip, _time, WrapMode.Loop) : Mathf.Min(_time, length));
    }

    private void EnsureState()
    {
        if (_initialized || Controller is null)
            return;
        _initialized = true;
        var start = Controller.stateMachine.defaultState;
        if (start is not null)
            Enter(start, 0f);
    }

    private void Enter(AnimatorState state, float normalizedTime)
    {
        _initialized = true;
        _next = null;
        _state = state;
        _time = normalizedTime * Length(state);
        Player(state)?.Sample(_time);
    }

    private bool TryBegin(IReadOnlyList<AnimatorStateTransition> transitions)
    {
        foreach (var t in transitions)
        {
            if (t.destinationState is null || (!t.canTransitionToSelf && ReferenceEquals(t.destinationState, _state)) || !TryTake(t))
                continue;
            BeginTransition(t.destinationState, t.hasFixedDuration ? t.duration : t.duration * Length(_state), t.offset);
            return true;
        }
        return false;
    }

    private bool TryTake(AnimatorStateTransition transition)
    {
        if (transition.hasExitTime)
        {
            float length = Length(_state);
            float normalized = length > 0f ? _time / length : 1f;
            float exit = transition.exitTime;
            // У зацикленных клипов время выхода — в каждом круге.
            if (IsLooping(_state) && exit < 1f)
                normalized -= MathF.Floor(normalized);
            if (normalized < exit)
                return false;
        }
        else if (transition.ConditionList.Count == 0)
        {
            return false; // без условий и без времени выхода Unity такой переход не берёт
        }

        foreach (var condition in transition.ConditionList)
        {
            int id = StringToHash(condition.parameter);
            float value = Value(id);
            bool isTrigger = Controller.FindParameter(condition.parameter)?.type == AnimatorControllerParameterType.Trigger;
            bool ok = condition.mode switch
            {
                AnimatorConditionMode.If => isTrigger ? _triggers.Contains(id) : value > 0.5f,
                AnimatorConditionMode.IfNot => isTrigger ? !_triggers.Contains(id) : value <= 0.5f,
                AnimatorConditionMode.Greater => value > condition.threshold,
                AnimatorConditionMode.Less => value < condition.threshold,
                AnimatorConditionMode.Equals => Mathf.Approximately(value, condition.threshold),
                AnimatorConditionMode.NotEqual => !Mathf.Approximately(value, condition.threshold),
                _ => false,
            };
            if (!ok)
                return false;
        }
        // Триггеры, на которых сработал переход, гасятся.
        foreach (var condition in transition.ConditionList)
        {
            if (condition.mode == AnimatorConditionMode.If
                && Controller.FindParameter(condition.parameter)?.type == AnimatorControllerParameterType.Trigger)
                _triggers.Remove(StringToHash(condition.parameter));
        }
        return true;
    }

    private float Value(int id) => _values.TryGetValue(id, out float value) ? value : 0f;

    private ClipPlayer Player(AnimatorState state)
    {
        if (state?.motion is not AnimationClip clip || !IsAlive)
            return null;
        if (!_players.TryGetValue(clip, out var player))
        {
            player = new ClipPlayer(clip, gameObject);
            _players[clip] = player;
        }
        return player;
    }

    private static float Length(AnimatorState state) => state?.motion is AnimationClip clip ? clip.length : 0f;

    private static bool IsLooping(AnimatorState state) => state?.motion is AnimationClip clip && clip.isLooping;

    private static uint[] BuildCrc()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }
}
