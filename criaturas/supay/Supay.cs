using Godot;

public partial class Supay : Enemigo
{
	private enum Estado
	{
		FueraDeEscena,
		Apareciendo,
		Persiguiendo,
		Atacando,
		Desapareciendo,
		Empujado
	}

	[Signal]
	public delegate void EmersionIniciadaEventHandler(float duracion);

	[Signal]
	public delegate void HundidoEventHandler();

	[Export]
	public float DuracionTemblorEmersion = 0.3f;

	[Export]
	public float DuracionDestello = 1.2f;

	[Export]
	public float EnergiaDestello = 2.0f;

	[Export]
	public float[] VelocidadPorActo = [200.0f, 240.0f, 280.0f];

	[Export]
	public float[] DanoPorActo = [0.25f, 0.30f, 0.35f];

	private float _velocidadPersecucion;
	private DiscoInti _discoInti;
	private Estado _estado = Estado.FueraDeEscena;
	private AnimatedSprite2D _chicote;
	private bool _recuperando = false;
	private Light2D _resplandor;
	private Tween _tweenDestello;
	private float _energiaReposo;
	private CpuParticles2D _humareda;
	private double _tiempoEmpujado;

	public bool EstaFueraDeEscena => _estado == Estado.FueraDeEscena;

	public override void _Ready()
	{
		base._Ready();

		_chicote = GetNode<AnimatedSprite2D>("Chicote");

		_resplandor = GetNode<Light2D>("Resplandor");
		_energiaReposo = _resplandor.Energy;

		_humareda = GetNode<CpuParticles2D>("Humareda");

		_chicote.AnimationFinished += OnChicoteAnimationFinished;
		_chicote.FrameChanged += OnChicoteFrameChanged;
		_sprite.AnimationFinished += OnAnimationFinished;
		_sprite.FrameChanged += OnFrameChanged;
		CambiarEstado(Estado.FueraDeEscena);
	}

	public override void _PhysicsProcess(double delta)
	{
		switch (_estado)
		{
			case Estado.Persiguiendo:
				if (_incaAMiAlcance)
				{
					CambiarEstado(Estado.Atacando);
				}
				else
				{
					Perseguir(delta, _velocidadPersecucion);
					ActualizarAnimacion();
				}
				break;
			case Estado.Atacando:
				if (_recuperando)
				{
					_tiempoRecuperacion -= delta;
					if (_tiempoRecuperacion <= 0)
					{
						CambiarEstado(Estado.Persiguiendo);
					}
				}
				break;
			case Estado.Empujado:
				_tiempoEmpujado -= delta;
				Velocity = Velocity.MoveToward(Vector2.Zero, DesaceleracionEmpuje * (float)delta);
				MoveAndSlide();
				if (_tiempoEmpujado <= 0)
				{
					CambiarEstado(Estado.Persiguiendo);
				}
				break;
		}
	}

	public override void _ExitTree()
	{
		base._ExitTree();

		if (_discoInti != null)
		{
			_discoInti.Tomado -= OnDiscoTomado;
			_discoInti.Liberado -= OnDiscoLiberado;
		}
	}

	public override void RecibirEmpuje(Vector2 impulso)
	{
		if (_estado is Estado.FueraDeEscena or Estado.Apareciendo or Estado.Desapareciendo)
		{
			return;
		}

		Velocity = impulso;
		CambiarEstado(Estado.Empujado);
	}

	public void Inicializar(Laberinto laberinto, Inca inca, DiscoInti discoInti)
	{
		_laberinto = laberinto;
		_inca = inca;
		_discoInti = discoInti;
		AjustarNivel(0);
		_discoInti.Tomado += OnDiscoTomado;
		_discoInti.Liberado += OnDiscoLiberado;
	}

	private void CambiarEstado(Estado nuevo)
	{
		_estado = nuevo;

		switch (nuevo)
		{
			case Estado.FueraDeEscena:
				Visible = false;
				SetDeferred(Node.PropertyName.ProcessMode, (int)ProcessModeEnum.Disabled);
				break;
			case Estado.Apareciendo:
				Visible = true;
				SetDeferred(Node.PropertyName.ProcessMode, (int)ProcessModeEnum.Inherit);
				_sprite.Play("emerger");
				_humareda.Restart();
				IniciarDestello();
				break;
			case Estado.Persiguiendo:
				IrHaciaElInca(_laberinto.PosicionMundoAIndiceMapa(_inca.GlobalPosition));
				break;
			case Estado.Atacando:
				IniciarAtaque();
				_tiempoRecuperacion = RecuperacionGolpe;
				_recuperando = false;
				break;
			case Estado.Desapareciendo:
				Velocity = Vector2.Zero;
				_chicote.Stop();
				_chicote.Visible = false;
				_sprite.PlayBackwards("emerger");
				break;
			case Estado.Empujado:
				_chicote.Stop();
				_chicote.Visible = false;
				_sprite.Play("idle-" + SufijoSprite);
				_tiempoEmpujado = DuracionEmpuje;
				break;
		}
	}

	private void OnDiscoTomado(Inca portador, Vector2 posicionTomado)
	{
		if (_estado is not Estado.FueraDeEscena and not Estado.Desapareciendo)
		{
			return;
		}

		if (_estado is Estado.FueraDeEscena)
		{
			GlobalPosition = _laberinto.ElegirPuntoEmergencia(posicionTomado);
			EmitSignal(SignalName.EmersionIniciada, DuracionTemblorEmersion);
		}

		CambiarEstado(Estado.Apareciendo);
	}

	private void OnDiscoLiberado()
	{
		if (_estado is Estado.Persiguiendo or Estado.Atacando or Estado.Empujado)
		{
			CambiarEstado(Estado.Desapareciendo);
		}
	}

	private void OnAnimationFinished()
	{
		if (_estado == Estado.Apareciendo)
		{
			if (_discoInti.EstaEnJuego)
			{
				CambiarEstado(Estado.Persiguiendo);
			}
			else
			{
				CambiarEstado(Estado.Desapareciendo);
			}
		}
		else if (_estado == Estado.Desapareciendo)
		{
			CambiarEstado(Estado.FueraDeEscena);
			EmitSignal(SignalName.Hundido);
		}
	}

	private void ActualizarAnimacion()
	{
		if (Velocity == Vector2.Zero)
		{
			_sprite.Play("idle-" + SufijoSprite);
			return;
		}

		MirarHacia(Velocity);
		_sprite.Play("walk-" + SufijoSprite);
	}

	private void OrientarChicote(Vector2 direccion)
	{
		switch (_ultimaDireccion)
		{
			case Direccion.Abajo:
				_chicote.Scale = new Vector2(3, 3);
				_chicote.Position = new Vector2(-30, 35);
				break;

			case Direccion.Arriba:
				_chicote.Scale = new Vector2(3, 3);
				_chicote.Position = new Vector2(30, 35);
				break;

			case Direccion.Derecha:
				_chicote.Scale = new Vector2(3, 3);
				_chicote.Position = new Vector2(20, 30);
				break;

			case Direccion.Izquierda:
				_chicote.Scale = new Vector2(-3, 3);
				_chicote.Position = new Vector2(-20, 30);
				break;
		}

		if (_chicote.Scale.X < 0)
		{
			_chicote.Rotation = (-direccion).Angle();
		}
		else
		{
			_chicote.Rotation = direccion.Angle();
		}
	}

	private void IniciarAtaque()
	{
		Velocity = Vector2.Zero;
		Vector2 direccion = GlobalPosition.DirectionTo(_inca.GlobalPosition);
		MirarHacia(direccion);
		_sprite.Play("ataque-" + SufijoSprite);
		OrientarChicote(direccion);
	}

	private void OnFrameChanged()
	{
		if (_estado == Estado.Atacando && _sprite.Frame == 1)
		{
			_chicote.Visible = true;
			_chicote.Play("azote");
		}
	}

	private void OnChicoteAnimationFinished()
	{
		_chicote.Visible = false;
		_sprite.Play("idle-" + SufijoSprite);
		_recuperando = true;
	}

	private void OnChicoteFrameChanged()
	{
		if (_incaAMiAlcance && _chicote.Frame == 2)
		{
			_inca.RecibirGolpe(DanoGolpe);
		}
	}

	private void IniciarDestello()
	{
		_tweenDestello?.Kill();
		_resplandor.Energy = EnergiaDestello;
		_tweenDestello = CreateTween();
		_tweenDestello.TweenProperty(_resplandor, Light2D.PropertyName.Energy.ToString(), _energiaReposo, DuracionDestello)
			.SetTrans(Tween.TransitionType.Cubic)
			.SetEase(Tween.EaseType.Out);
	}

	public void AjustarNivel(int colocados)
	{
		int actoVelocidad = Mathf.Min(colocados, VelocidadPorActo.Length - 1);
		int actoDano = Mathf.Min(colocados, DanoPorActo.Length - 1);

		_velocidadPersecucion = VelocidadPorActo[actoVelocidad];
		DanoGolpe = DanoPorActo[actoDano];
	}
}
