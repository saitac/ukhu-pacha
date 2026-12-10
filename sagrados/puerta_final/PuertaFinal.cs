using Godot;

public partial class PuertaFinal : StaticBody2D
{
	/// <summary>
	/// Se emite al colocar cada disco, EXCEPTO el último.
	/// Al colocar el último se emite Abierta en su lugar.
	/// </summary>
	[Signal]
	public delegate void DiscoColocadoEventHandler(int colocados);

	/// <summary>
	/// Se emite al colocar el último disco, cuando la losa terminó de hundirse.
	/// </summary>
	[Signal]
	public delegate void AbiertaEventHandler();

	/// <summary>
	/// Se emite cuando el Inca entra al fondo del portal.
	/// Solo puede ocurrir después de HabilitarPaso().
	/// </summary>
	[Signal]
	public delegate void IncaCruzoEventHandler();

	[Export]
	public float DuracionApertura = 5.0f;

	[Export]
	public float DuracionBrillo = 1.2f;

	[Export]
	public Color ColorBrillo = new Color(3.0f, 2.5f, 1.5f);

	[Export]
	public float EnergiaLuz = 1.5f;

	private Sprite2D _losa;
	private Sprite2D[] _discos;
	private Area2D _zona;
	private PointLight2D _luzInti;
	private CollisionShape2D _colisionLosa;
	private Area2D _zonaVictoria;
	private DiscoInti _discoInti = null;
	private Node2D _nodoDiscos;
	private int _colocados = 0;
	private Vector2 _losaOffset;
	private Rect2 _losaRegion;
	private const int FilaSuelo = 59;
	private const int FilaTechoLosa = 18;

	public int TotalDiscos => _discos.Length;
	public int TotalDiscosColocados => _colocados;

	public override void _Ready()
	{
		_losa = GetNode<Sprite2D>("Losa");
		_losaOffset = _losa.Offset;
		_losaRegion = _losa.RegionRect;

		_nodoDiscos = GetNode<Node2D>("Discos");

		_discos = new Sprite2D[]
		{
			GetNode<Sprite2D>("Discos/Disco1"),
			GetNode<Sprite2D>("Discos/Disco2"),
			GetNode<Sprite2D>("Discos/Disco3")
		};

		_luzInti = GetNode<PointLight2D>("LuzInti");
		_colisionLosa = GetNode<CollisionShape2D>("ColisionLosa");
		_zonaVictoria = GetNode<Area2D>("ZonaVictoria");
		_zona = GetNode<Area2D>("ZonaColocacion");
		_zona.BodyEntered += IntentarColocar;
		_zonaVictoria.BodyEntered += AlEntrarZonaVictoria;
	}

	private void ColocarDisco()
	{
		if (_colocados >= _discos.Length)
		{
			GD.PushWarning("PuertaFinal ya tiene todos sus discos; ColocarDisco() ignorado");
			return;
		}

		_discos[_colocados].Visible = true;
		_colocados++;

		if (_colocados == _discos.Length)
		{
			Tween tweenApertura = CreateTween();
			tweenApertura.TweenProperty(_nodoDiscos, Node2D.PropertyName.Modulate.ToString(), ColorBrillo, DuracionBrillo);
			tweenApertura.Parallel().TweenProperty(_luzInti, PointLight2D.PropertyName.Energy.ToString(), EnergiaLuz, DuracionBrillo);
			tweenApertura.TweenMethod(Callable.From<float>(HundirLosa), 0f, (float)(FilaSuelo - FilaTechoLosa), DuracionApertura)
				.SetTrans(Tween.TransitionType.Cubic)
				.SetEase(Tween.EaseType.Out);

			tweenApertura.TweenCallback(Callable.From(() => EmitSignal(SignalName.Abierta)));
		}
		else
		{
			EmitSignal(SignalName.DiscoColocado, _colocados);
		}
	}

	private void AlTomarDisco(Inca portador, Vector2 posicionTomado)
	{
		if (_zona.OverlapsBody(portador))
		{
			IntentarColocar(portador);
		}
	}

	public void Inicializar(DiscoInti disco)
	{
		_discoInti = disco;
		_discoInti.Tomado += AlTomarDisco;
	}

	private void IntentarColocar(Node2D body)
	{
		if (body is not Inca)
		{
			return;
		}

		if (_discoInti == null || !_discoInti.EstaCargado)
		{
			return;
		}

		_discoInti.Entregar();
		ColocarDisco();
	}

	private void AlEntrarZonaVictoria(Node2D body)
	{
		EmitSignal(SignalName.IncaCruzo);
	}

	private void HundirLosa(float d)
	{
		float filas = Mathf.Round(d);
		_losa.Offset = _losaOffset + new Vector2(0, filas);
		_losa.RegionRect = new Rect2(_losaRegion.Position, new Vector2(_losaRegion.Size.X, FilaSuelo - filas));
	}

	/// <summary>
	/// Solo debug (tecla F4): coloca un disco sin pasar por IntentarColocar.
	/// No llama a Entregar(): el disco real sigue en juego y el Supay no se hunde.
	/// </summary>
	public void DebugColocarDisco()
	{
		ColocarDisco();
	}

	/// <summary>
	/// Permite al Inca cruzar el portal: desactiva la colisión sólida de la puerta.
	/// No se llama al abrirse la losa; lo decide Laberinto
	/// (en Fase 7, recién al aturdir al Amaru).
	/// </summary>
	public void HabilitarPaso()
	{
		_colisionLosa.SetDeferred(CollisionShape2D.PropertyName.Disabled, true);
		_zonaVictoria.SetDeferred(Area2D.PropertyName.Monitoring, true);
	}
}
