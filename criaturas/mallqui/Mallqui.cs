using Godot;

public partial class Mallqui : Enemigo
{
	private enum Estado
	{
		Patrulla,
		Persecucion,
		Ataque,
		Aturdido,
		Sacudido,
		Empujado
	}

	private const uint CapaMundo = 1;

	[Export]
	public bool Depuracion = false;

	[Export]
	public float VelocidadPatrulla = 80f;

	[Export]
	public float VelocidadPersecucion = 180f;

	[Export]
	public int DistanciaMinPatrulla = 2;

	[Export]
	public int DistanciaMaxPatrulla = 4;

	[Export]
	public float EsperaMin = 1.5f;

	[Export]
	public float EsperaMax = 4.0f;

	[Export]
	public float RadioVision = 300f;

	[Export]
	public float DuracionAturdimiento = 5f;

	[Export]
	public float DuracionSacudido = 0.5f;

	private CollisionShape2D _formaColision;
	private double _tiempoEspera;
	private Estado _estado = Estado.Patrulla;
	private Label _etiquetaDepuracion;
	private Vigor _vigor;
	private double _tiempoAturdimiento;
	private double _tiempoSacudido;
	private bool _pasoPermitido = false;
	private double _tiempoEmpujado;

	public override void _Ready()
	{
		base._Ready();

		_tiempoEspera = GD.RandRange(EsperaMin, EsperaMax);
		_formaColision = GetNode<CollisionShape2D>("CollisionShape2D");
		_vigor = GetNode<Vigor>("Vigor");

		// Solo por depuración
		_etiquetaDepuracion = GetNode<Label>("EtiquetaDepuracion");
		_etiquetaDepuracion.Visible = Depuracion;

		_vigor.Agotado += OnVigorAgotado;
		_sprite.FrameChanged += OnFrameChanged;
	}

	public override void _PhysicsProcess(double delta)
	{
		switch (_estado)
		{
			case Estado.Patrulla:
				if (PuedeVerAlInca())
				{
					CambiarEstado(Estado.Persecucion);
				}
				else
				{
					Patrullar(delta);
				}
				break;
			case Estado.Persecucion:
				if (!PuedeVerAlInca())
				{
					CambiarEstado(Estado.Patrulla);
				}
				else if (_incaAMiAlcance)
				{
					CambiarEstado(Estado.Ataque);
				}
				else
				{
					Perseguir(delta, VelocidadPersecucion);
				}
				break;
			case Estado.Ataque:
				_tiempoRecuperacion -= delta;

				if (_tiempoRecuperacion <= 0)
				{
					RetomarActividad();
				}

				break;
			case Estado.Aturdido:
				_tiempoAturdimiento -= delta;
				if (_tiempoAturdimiento <= 0)
				{
					_vigor.Restaurar();
					RetomarActividad();
				}
				break;
			case Estado.Sacudido:
				_tiempoSacudido -= delta;
				if (_tiempoSacudido <= 0)
				{
					RetomarActividad();
				}
				break;
			case Estado.Empujado:
				_tiempoEmpujado -= delta;
				Velocity = Velocity.MoveToward(Vector2.Zero, DesaceleracionEmpuje * (float)delta);
				MoveAndSlide();
				if (_tiempoEmpujado <= 0)
				{
					RetomarActividad();
				}
				break;
		}

		ActualizarAnimacion();

		if (_pasoPermitido && _estado != Estado.Aturdido && !_incaAMiAlcance)
		{
			PermitirPaso(false);
		}

		if (Depuracion)
		{
			_etiquetaDepuracion.Text = $"{Name}\n{_estado}\nalcance: {_incaAMiAlcance}";
		}
	}

	public override void RecibirGolpe(float dano)
	{
		if (_vigor.EstaAgotado)
		{
			return;
		}

		_vigor.Modificar(_vigor.Maximo * -dano);

		if (!_vigor.EstaAgotado)
		{
			CambiarEstado(Estado.Sacudido);
		}
	}

	public override void RecibirEmpuje(Vector2 impulso)
	{
		if (_estado == Estado.Aturdido)
		{
			return;
		}

		Velocity = impulso;
		CambiarEstado(Estado.Empujado);
	}

	public void Inicializar(Laberinto laberinto, Inca inca)
	{
		_laberinto = laberinto;
		_inca = inca;
	}

	public Rect2 AreaGlobal()
	{
		Rect2 local = _formaColision.Shape.GetRect();
		Rect2 global = new(local.Position + _formaColision.GlobalPosition, local.Size);
		return global;
	}

	private void Patrullar(double delta)
	{
		if (!RutaTerminada)
		{
			AvanzarPorRuta(delta, VelocidadPatrulla);
			return;
		}

		// Llegué al destino: espero y luego elijo uno nuevo
		Velocity = Vector2.Zero;

		if (_tiempoEspera > 0)
		{
			_tiempoEspera -= delta;
			return;
		}

		Vector2 destino = _laberinto.ElegirDestinoPatrulla(GlobalPosition, DistanciaMinPatrulla, DistanciaMaxPatrulla);
		IrA(destino);
		_tiempoEspera = GD.RandRange(EsperaMin, EsperaMax);
	}

	private bool PuedeVerAlInca()
	{
		if (GlobalPosition.DistanceSquaredTo(_inca.GlobalPosition) > RadioVision * RadioVision)
		{
			return false;
		}

		PhysicsDirectSpaceState2D espacio = GetWorld2D().DirectSpaceState;
		PhysicsRayQueryParameters2D consulta = PhysicsRayQueryParameters2D.Create(GlobalPosition, _inca.GlobalPosition, CapaMundo);
		Godot.Collections.Dictionary resultado = espacio.IntersectRay(consulta);

		// el rayo solo mira la capa mundo: si no chocó, nada tapa la vista
		return resultado.Count == 0;
	}

	private void CambiarEstado(Estado nuevo)
	{
		if (nuevo == _estado)
		{
			return;
		}

		_estado = nuevo;

		if (_estado == Estado.Persecucion)
		{
			IrHaciaElInca(_laberinto.PosicionMundoAIndiceMapa(_inca.GlobalPosition));
		}
		else if (_estado == Estado.Ataque)
		{
			IniciarAtaque();
			_tiempoRecuperacion = RecuperacionGolpe;
		}
		else if (_estado == Estado.Aturdido)
		{
			Velocity = Vector2.Zero;
			_tiempoAturdimiento = DuracionAturdimiento;
			PermitirPaso(true);
		}
		else if (_estado == Estado.Sacudido)
		{
			Velocity = Vector2.Zero;
			_tiempoSacudido = DuracionSacudido;
		}
		else if (_estado == Estado.Empujado)
		{
			_tiempoEmpujado = DuracionEmpuje;
		}
	}

	private void ActualizarAnimacion()
	{
		if (_estado == Estado.Ataque)
		{
			return;
		}

		if (Velocity == Vector2.Zero)
		{
			string prefijo = _estado switch
			{
				Estado.Aturdido => "aturdido-",
				_ => "idle-"
			};
			_sprite.Play(prefijo + SufijoSprite);
			return;
		}

		MirarHacia(Velocity);
		_sprite.Play("walk-" + SufijoSprite);
	}

	private void IniciarAtaque()
	{
		Velocity = Vector2.Zero;
		MirarHacia(GlobalPosition.DirectionTo(_inca.GlobalPosition));
		_sprite.Play("ataque-" + SufijoSprite);
	}

	private void OnVigorAgotado()
	{
		CambiarEstado(Estado.Aturdido);
	}

	private void RetomarActividad()
	{
		if (PuedeVerAlInca())
		{
			CambiarEstado(Estado.Persecucion);
		}
		else
		{
			CambiarEstado(Estado.Patrulla);
		}
	}

	private void OnFrameChanged()
	{
		if (_estado == Estado.Ataque && _sprite.Frame == 1 && _incaAMiAlcance)
		{
			_inca.RecibirGolpe(DanoGolpe);
		}
	}

	private void PermitirPaso(bool permitir)
	{
		_pasoPermitido = permitir;

		if (_pasoPermitido)
		{
			AddCollisionExceptionWith(_inca);
			_inca.AddCollisionExceptionWith(this);
		}
		else
		{
			RemoveCollisionExceptionWith(_inca);
			_inca.RemoveCollisionExceptionWith(this);
		}
	}
}
