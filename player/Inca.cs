using Godot;

public partial class Inca : CharacterBody2D
{
	[Signal]
	public delegate void MurioEventHandler();

	[Signal]
	public delegate void AccionDeCombateEventHandler();

	[Signal]
	public delegate void EnfriamientoPumaCambiadoEventHandler(float progreso);

	[Signal]
	public delegate void CondorIniciadoEventHandler();

	[Signal]
	public delegate void CondorTerminadoEventHandler();

	[Signal]
	public delegate void CargasCondorCambiadasEventHandler(int cargas);

	[Export]
	public float ProporcionGracia = 0.5f;

	[Export]
	public float DuracionSobresalto = 0.3f;

	[Export]
	public float DuracionRecuperacionMacana = 0.3f;

	[Export]
	public float DanoDeMacana = 0.5f;

	[Export]
	public float EnfriamientoPuma = 30f;

	[Export]
	public float DuracionOndaPuma = 0.4f;

	[Export]
	public float FuerzaPuma = 600f;

	[Export]
	public float RadioPuma = 192f;

	[Export]
	public int CargasInicialesCondor = 1;

	[Export]
	public float DuracionVistaCondor = 5.0f;

	// 1 inicial + 1 por disco 1 y 2
	[Export]
	public int MaxCargasCondor = 3;

	private const float DuracionSubida = 0.5f;
	private const float DuracionBajada = 0.8f;
	private const float EnergiaDestello = 2.5f;
	private const float AlturaSobresalto = 10f;

	private static readonly Color ColorCura = new(0.61f, 0.82f, 0.42f);
	private static readonly Color ColorGolpe = new(0.85f, 0.15f, 0.12f);

	private float _speed = 300;
	private AnimatedSprite2D _incaSprite;
	private Antorcha _antorcha;
	private Vigor _vigor;
	private PointLight2D _destello;
	private Direccion _incaUltimaDireccion = Direccion.Abajo;
	private Tween _tweenDestello;
	private CollisionShape2D _formaColision;
	private float _tiempoSobresalto;
	private Tween _tweenSobresalto;
	private Vector2 _posicionReposoSprite;
	private bool _invulnerable = false;
	private bool _atacando = false;
	private float _tiempoRecuperacionMacana;
	private Area2D _zonaMacana;
	private float _pumaRestante = 0;
	private Sprite2D _ondaPuma;
	private Tween _tweenOndaPuma;
	private Area2D _zonaPuma;
	private int _cargasActualesCondor;
	private float _tiempoVistaCondor;
	public int CargasActualesCondor
	{
		get => _cargasActualesCondor;
		private set
		{
			_cargasActualesCondor = value;
			EmitSignal(SignalName.CargasCondorCambiadas, value);
		}
	}

	public Vector2 CentroCuerpo => _formaColision.GlobalPosition;
	public Direccion UltimaDireccion => _incaUltimaDireccion;

	public override void _Ready()
	{
		_incaSprite = GetNode<AnimatedSprite2D>("AnimatedSprite2D");
		_posicionReposoSprite = _incaSprite.Position;
		_formaColision = GetNode<CollisionShape2D>("CollisionShape2D");
		_antorcha = GetNode<Antorcha>("antorcha");
		_vigor = GetNode<Vigor>("Vigor");
		_destello = GetNode<PointLight2D>("Destello");
		_zonaMacana = GetNode<Area2D>("ZonaMacana");
		_ondaPuma = GetNode<Sprite2D>("OndaPuma");
		_zonaPuma = GetNode<Area2D>("ZonaPuma");

		CollisionShape2D zonaPumaCollision = _zonaPuma.GetNode<CollisionShape2D>("CollisionShape2D");
		((CircleShape2D)zonaPumaCollision.Shape).Radius = RadioPuma;

		CargasActualesCondor = CargasInicialesCondor;

		_antorcha.Apagada += OnAntorchaApagada;
		_vigor.Agotado += Morir;
		_incaSprite.AnimationFinished += OnAnimationFinishedInca;
		_incaSprite.FrameChanged += OnFrameChangedInca;
	}

	public override void _PhysicsProcess(double delta)
	{
		float pumaRestanteAnterior = _pumaRestante;
		_pumaRestante = Mathf.Max(_pumaRestante - (float)delta, 0f);

		if (pumaRestanteAnterior > 0)
		{
			float pumaProgreso = 1 - (_pumaRestante / EnfriamientoPuma);
			EmitSignal(SignalName.EnfriamientoPumaCambiado, pumaProgreso);
		}

		if (_tiempoSobresalto > 0)
		{
			_tiempoSobresalto -= (float)delta;
			Velocity = Vector2.Zero;
			ActualizaAnimacion(Vector2.Zero);
			return;
		}

		if (_atacando)
		{
			return;
		}

		if (_tiempoRecuperacionMacana > 0)
		{
			_tiempoRecuperacionMacana -= (float)delta;
			return;
		}

		if (_tiempoVistaCondor > 0)
		{
			_tiempoVistaCondor -= (float)delta;
			Velocity = Vector2.Zero;
			ActualizaAnimacion(Vector2.Zero);
			if (_tiempoVistaCondor <= 0)
			{
				EmitSignal(SignalName.CondorTerminado);
			}
			return;
		}

		if (Input.IsActionJustPressed("atacar"))
		{
			IniciarAtaque();
			return;
		}

		if (Input.IsActionJustPressed("puma"))
		{
			if (!_vigor.EstaAgotado && _pumaRestante <= 0)
			{
				MostrarOndaPuma();
				EmpujarEnemigos();
				EmitSignal(SignalName.AccionDeCombate);
				_pumaRestante = EnfriamientoPuma;
			}
		}

		if (Input.IsActionJustPressed("condor"))
		{
			if (!_vigor.EstaAgotado && CargasActualesCondor > 0)
			{
				CargasActualesCondor -= 1;
				_tiempoVistaCondor = DuracionVistaCondor;
				EmitSignal(SignalName.CondorIniciado);
			}
		}

		Vector2 direccion = Input.GetVector("move_left", "move_right", "move_up", "move_down");
		ActualizaAnimacion(direccion);
		Velocity = direccion * _speed;
		MoveAndSlide();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (!OS.IsDebugBuild())
		{
			return;
		}

		if (@event.IsActionPressed("debug_recargar"))
		{
			RecargarAntorcha();
		}

		if (@event.IsActionPressed("debug_invulnerable"))
		{
			_invulnerable = !_invulnerable;
			GD.Print($"Invulnerable: {_invulnerable}");
		}
	}

	private void ActualizaAnimacion(Vector2 direccion)
	{
		if (direccion == Vector2.Zero)
		{
			_incaSprite.Play("idle-" + _incaUltimaDireccion.Sufijo());
			_antorcha.Orientar(_incaUltimaDireccion);
			return;
		}

		_incaUltimaDireccion = DireccionExtensions.DesdeVector(direccion);

		_incaSprite.Play("walk-" + _incaUltimaDireccion.Sufijo() + "-inca");
		_antorcha.Orientar(_incaUltimaDireccion);
	}

	public void IniciarRecargaAntorcha()
	{
		RecargarAntorcha();
		_antorcha.PausarConsumo(true);
	}

	public void DetenerRecargaAntorcha()
	{
		_antorcha.PausarConsumo(false);
	}

	private void Morir()
	{
		EmitSignal(SignalName.Murio);
	}

	private void OnAntorchaApagada()
	{
		float tasa = _vigor.Maximo / (_antorcha.TiempoMaximo * ProporcionGracia);
		_vigor.IniciarDrenaje(tasa);
	}

	private void RecargarAntorcha()
	{
		_antorcha.Recargar();
		_vigor.DetenerDrenaje();
	}

	public bool ChaccharCoca(float curacion)
	{
		if (_vigor.EstaAgotado || _vigor.EstaLleno)
		{
			return false;
		}
		_vigor.Modificar(_vigor.Maximo * curacion);
		Destellar(ColorCura);
		return true;
	}

	public void RecibirGolpe(float dano)
	{
		if (_invulnerable || _vigor.EstaAgotado)
		{
			return;
		}

		_vigor.Modificar(_vigor.Maximo * -dano);
		Destellar(ColorGolpe);
	}

	public Rect2 AreaGlobal()
	{
		Rect2 local = _formaColision.Shape.GetRect();
		Rect2 global = new(local.Position + _formaColision.GlobalPosition, local.Size);
		return global;
	}

	public void OnSupayEmergio(float duracion)
	{
		_atacando = false;
		_tiempoRecuperacionMacana = 0;

		_tiempoSobresalto = DuracionSobresalto;
		Vector2 posicionSobresaltoSprite = _posicionReposoSprite + new Vector2(0, -AlturaSobresalto);

		_tweenSobresalto?.Kill();

		_tweenSobresalto = CreateTween();
		_tweenSobresalto.TweenProperty(_incaSprite, AnimatedSprite2D.PropertyName.Position.ToString(), posicionSobresaltoSprite, DuracionSobresalto / 2)
			.SetTrans(Tween.TransitionType.Cubic)
			.SetEase(Tween.EaseType.Out);

		_tweenSobresalto.TweenProperty(_incaSprite, AnimatedSprite2D.PropertyName.Position.ToString(), _posicionReposoSprite, DuracionSobresalto / 2)
			.SetTrans(Tween.TransitionType.Cubic)
			.SetEase(Tween.EaseType.In);
	}

	public void AgregarCargaCondor()
	{
		if (CargasActualesCondor >= MaxCargasCondor)
		{
			return;
		}
		CargasActualesCondor++;
	}

	private void Destellar(Color color)
	{
		// evita dos tweens peleando por energy si come hojas seguidas
		_tweenDestello?.Kill();
		_destello.Color = color;
		_tweenDestello = CreateTween();
		_tweenDestello.SetTrans(Tween.TransitionType.Sine);
		_tweenDestello.SetEase(Tween.EaseType.Out);

		_tweenDestello.TweenProperty(_destello, "energy", EnergiaDestello, DuracionSubida);
		_tweenDestello.TweenProperty(_destello, "energy", 0f, DuracionBajada);
	}

	private void OrientarZonaMacana()
	{
		switch (_incaUltimaDireccion)
		{
			case Direccion.Abajo:
				_zonaMacana.RotationDegrees = 90f;
				break;
			case Direccion.Arriba:
				_zonaMacana.RotationDegrees = -90f;
				break;
			case Direccion.Derecha:
				_zonaMacana.RotationDegrees = 0f;
				break;
			case Direccion.Izquierda:
				_zonaMacana.RotationDegrees = 180f;
				break;
		}
	}

	private void IniciarAtaque()
	{
		Velocity = Vector2.Zero;
		_atacando = true;
		OrientarZonaMacana();
		_incaSprite.Play("ataque-" + _incaUltimaDireccion.Sufijo());
		EmitSignal(SignalName.AccionDeCombate);
	}

	private void OnAnimationFinishedInca()
	{
		_atacando = false;
		_tiempoRecuperacionMacana = DuracionRecuperacionMacana;
	}

	private void OnFrameChangedInca()
	{
		if (_atacando && _incaSprite.Frame == 1)
		{
			foreach (Node2D cuerpo in _zonaMacana.GetOverlappingBodies())
			{
				if (cuerpo is Enemigo enemigo)
				{
					enemigo.RecibirGolpe(DanoDeMacana);
				}
			}
		}
	}

	private void MostrarOndaPuma()
	{
		_tweenOndaPuma?.Kill();
		_ondaPuma.Visible = true;
		_ondaPuma.Scale = new Vector2(0.2f, 0.2f);
		Color modulateColor = _ondaPuma.Modulate;
		modulateColor.A = 1f;
		_ondaPuma.Modulate = modulateColor;

		float escalaFinal = RadioPuma / (_ondaPuma.Texture.GetWidth() / 2f);

		_tweenOndaPuma = CreateTween();
		_tweenOndaPuma.TweenProperty(_ondaPuma, Sprite2D.PropertyName.Scale.ToString(), new Vector2(escalaFinal, escalaFinal), DuracionOndaPuma)
			.SetTrans(Tween.TransitionType.Cubic)
			.SetEase(Tween.EaseType.Out);
		_tweenOndaPuma.Parallel().TweenProperty(_ondaPuma, $"{Sprite2D.PropertyName.Modulate}:a", 0.0f, DuracionOndaPuma)
			.SetTrans(Tween.TransitionType.Linear);

		_tweenOndaPuma.TweenCallback(Callable.From(()=>_ondaPuma.Visible = false));
	}

	private void EmpujarEnemigos()
	{
		foreach(Node2D cuerpo in _zonaPuma.GetOverlappingBodies())
		{
			if (cuerpo is Enemigo enemigo)
			{
				Vector2 direccion = GlobalPosition.DirectionTo(enemigo.GlobalPosition);
				enemigo.RecibirEmpuje(direccion * FuerzaPuma);
			}
		}
	}
}
