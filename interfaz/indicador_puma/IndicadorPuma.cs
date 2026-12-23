using Godot;

public partial class IndicadorPuma : CanvasLayer
{
	private TextureProgressBar _icono;
	public override void _Ready()
	{
		_icono = GetNode<TextureProgressBar>("Icono");
		Actualizar(1);
	}

	public void Actualizar(float progreso)
	{
		_icono.Value = progreso;
	}
}
