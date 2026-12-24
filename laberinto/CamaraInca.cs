using Godot;

public partial class CamaraInca : Camera2D
{
	private const float ZoomJuego = 1.0f;
	private const float ZoomMapa = 0.2f;
	private const float IntensidadMaximaTemblor = 4.0f;
	private const float DuracionZoomCondor = 0.5f;

	private bool _vistaMapa = false;
	private float _duracionAviso = 0.0f;
	private float _transcurridoAviso = 0.0f;
	private float _duracionGolpe = 0.0f;
	private float _transcurridoGolpe = 0.0f;
	private Tween _tweenVistaCondor;

	public override void _UnhandledInput(InputEvent @event)
	{
		// Solo funciona en modo debug.
		if (!OS.IsDebugBuild())
		{
			return;
		}

		if (@event.IsActionPressed("debug_zoom"))
		{
			_vistaMapa = !_vistaMapa;
			Zoom = Vector2.One * (_vistaMapa ? ZoomMapa : ZoomJuego);
		}
	}

	public override void _Process(double delta)
	{
		if (_duracionAviso <= 0.0f && _duracionGolpe <= 0.0f)
		{
			return;
		}

		float intensidadAviso = 0.0f;

		if (_duracionAviso > 0.0f)
		{
			_transcurridoAviso += (float)delta;
			float progreso = Mathf.Min(_transcurridoAviso / _duracionAviso, 1.0f);
			intensidadAviso = IntensidadMaximaTemblor * progreso;
		}

		float intensidadGolpe = 0.0f;
		if (_duracionGolpe > 0.0f)
		{
			_transcurridoGolpe += (float)delta;
			float progreso = Mathf.Min(_transcurridoGolpe / _duracionGolpe, 1.0f);
			intensidadGolpe = IntensidadMaximaTemblor * (1 - progreso);
			if (progreso >= 1.0f)
			{
				_duracionGolpe = 0.0f;
			}
		}

		float intensidad = intensidadAviso + intensidadGolpe;

		Offset = new Vector2((float)GD.RandRange(-intensidad, intensidad), (float)GD.RandRange(-intensidad, intensidad));
	}

	public void OnAvisoIniciado(float duracion)
	{
		_duracionAviso = duracion;
		_transcurridoAviso = 0.0f;
	}

	public void OnMutacionOcurrida()
	{
		_duracionAviso = 0.0f;
		Offset = Vector2.Zero;
	}

	public void OnGolpeIniciado(float duracion)
	{
		_duracionGolpe = duracion;
		_transcurridoGolpe = 0.0f;
	}

	private void AnimarZoom(float zoomFinal)
	{
		_tweenVistaCondor?.Kill();
		_tweenVistaCondor = CreateTween();
		_tweenVistaCondor.TweenProperty(this, Camera2D.PropertyName.Zoom.ToString(), Vector2.One * zoomFinal, DuracionZoomCondor)
			.SetTrans(Tween.TransitionType.Cubic)
			.SetEase(Tween.EaseType.InOut);
	}

	public void AlejarVistaCondor() => AnimarZoom(ZoomMapa);

	public void AcercarVistaCondor() => AnimarZoom(ZoomJuego);
}
