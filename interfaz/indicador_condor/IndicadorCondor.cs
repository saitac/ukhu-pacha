using Godot;

public partial class IndicadorCondor : CanvasLayer
{
	private static readonly Color ColorApagado = new(0.25f, 0.25f, 0.25f);

	private TextureRect _icono;
	private Label _cantidad;
	public override void _Ready()
	{
		_icono = GetNode<TextureRect>("Fila/Icono");
		_cantidad = GetNode<Label>("Fila/Cantidad");
	}

	public void Actualizar(int cargas)
	{
		_cantidad.Text = $"x{cargas}";
		_icono.Modulate = cargas == 0 ? ColorApagado : Colors.White;
	}
}
