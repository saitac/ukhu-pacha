using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Laberinto : Node2D
{
	[Export] public PackedScene EscenaTotemWiracocha { get; set; }

	[Export] public PackedScene EscenaHojaCoca { get; set; }

	[Export] public PackedScene EscenaMallqui { get; set; }

	[Export] public PackedScene EscenaDiscoInti { get; set; }

	[Export] public PackedScene EscenaSupay { get; set; }

	[Export] public PackedScene EscenaPuertaFinal { get; set; }

	RandomNumberGenerator _rng;
	TileMapLayer _Piso;
	TileMapLayer _Muros;
	Inca _Inca;
	Timer _TimerMutacion;
	CamaraInca _CamaraInca;
	PolvoTecho _PolvoTecho;
	PolvoPuertas _PolvoPuertas;
	DiscoInti _discoInti;
	Supay _supay;
	PuertaFinal _puertaFinal;
	ContadorDiscos _contadorDiscos;
	CanvasModulate _oscuridad;
	CanvasLayer _cartelVictoria;
	IndicadorPuma _indicadorPuma;
	IndicadorCondor _indicadorCondor;
	bool _regeneracionPendiente;

	private enum Celda
	{
		Piso,
		Muro
	}

	// _mapa solo ve interior, no muro perimetral que es manejado por PintarMuroPerimetral()
	Celda[,] _mapa = new Celda[LaberintoConfig.Grilla.Alto - 2, LaberintoConfig.Grilla.Ancho - 2];

	List<Rect2I> _bloques;
	List<PuertaPosible> _puertasPosibles;
	private Dictionary<int, int> _puertasAbiertas;

	private enum PuertaOrientacion
	{
		Horizontal, // bloques lado a lado (izquierdo | derecho): el muro es vertical y la puerta se cruza de izquierda a derecha
		Vertical // bloques uno encima del otro (arriba / abajo): el muro es horizontal y la puerta se cruza de arriba hacia abajo
	}

	// Posible puerta entre dos bloques vecinos (todavía no tallada).
	// PrimeraValida..UltimaValida: filas (Horizontal) o columnas (Vertical) donde puede ir la puerta.
	// PrimeraLineaMuro: primera columna (Horizontal) o fila (Vertical) del muro compartido.
	// El muro ocupa GrosorMuroCompartido líneas desde ahí (PrimeraLineaMuro .. PrimeraLineaMuro + GrosorMuroCompartido - 1),
	// porque CerrarBloque pinta un borde de GrosorBorde en cada bloque y los dos bordes quedan pegados.
	private record struct PuertaPosible(int IndiceBloqueA, int IndiceBloqueB, PuertaOrientacion Orientacion,
	int PrimeraValida, int UltimaValida, int PrimeraLineaMuro);

	private enum EstadoCiclo
	{
		Calma,
		Aviso
	}

	private EstadoCiclo _estadoCiclo;
	private AStarGrid2D _navegacion;

	private readonly List<HojaCoca> _hojasCoca = [];
	private readonly List<Mallqui> _mallquis = [];
	private readonly List<Node2D> _totems = [];
	private readonly Dictionary<Vector2I, Ocupante> _ocupantes = [];

	// Desplazamientos usados para buscar una celda transitable cercana.
	// El orden importa: primero la celda misma (Zero), después sus 4 vecinas.
	private static readonly Vector2I[] _desplazamientos = [Vector2I.Zero, Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right];

	// Índice del bloque donde está el Inca. Se recalcula en cada lectura y es relativo
	// a la _bloques actual: leído antes o después de Particionar da índices de cuevas distintas.
	// Si el valor debe mantenerse durante un método, guárdalo en una variable local.
	private int BloqueInca => IndiceBloqueDe(PosicionMundoAIndiceMapa(_Inca.GlobalPosition));

	// Declaro evento que indica que quedan N (DuracionAviso) segundos antes de que mute la cueva
	[Signal]
	public delegate void AvisoIniciadoEventHandler(float duracion);

	// Declaro evento que indica que la mutación ya ocurrió
	[Signal]
	public delegate void MutacionOcurridaEventHandler();

	[Signal]
	public delegate void PuertasCambiadasEventHandler(Godot.Collections.Array<Rect2> areasPuertas);

	[Signal]
	public delegate void NavegacionActualizadaEventHandler();

	public override void _Ready()
	{
		_rng = new RandomNumberGenerator
		{
			//Seed = 12345   // descomentar para mapa reproducible
		};

		GD.Print($"Semilla: {_rng.Seed}");

		_Piso = GetNode<TileMapLayer>("Piso");
		_Muros = GetNode<TileMapLayer>("Muros");
		_Muros.Modulate = new Color(0.6f, 0.6f, 0.6f);
		_Inca = GetNode<Inca>("Inca");
		_CamaraInca = GetNode<CamaraInca>("Inca/CamaraInca");
		_PolvoTecho = GetNode<PolvoTecho>("Inca/CamaraInca/PolvoTecho");
		_PolvoPuertas = GetNode<PolvoPuertas>("PolvoPuertas");
		_TimerMutacion = GetNode<Timer>("TimerMutacion");
		_contadorDiscos = GetNode<ContadorDiscos>("ContadorDiscos");
		_oscuridad = GetNode<CanvasModulate>("Oscuridad");
		_cartelVictoria = GetNode<CanvasLayer>("CartelVictoria");
		_indicadorPuma = GetNode<IndicadorPuma>("IndicadorPuma");
		_indicadorCondor = GetNode<IndicadorCondor>("IndicadorCondor");

		_TimerMutacion.Timeout += OnCicloPuertas;

		AvisoIniciado += _CamaraInca.OnAvisoIniciado;
		MutacionOcurrida += _CamaraInca.OnMutacionOcurrida;

		AvisoIniciado += _PolvoTecho.OnAvisoIniciado;
		MutacionOcurrida += _PolvoTecho.OnMutacionOcurrida;

		PuertasCambiadas += _PolvoPuertas.OnPuertasCambiadas;

		_Inca.Murio += OnIncaMurio;
		_Inca.EnfriamientoPumaCambiado += OnEnfriamientoPumaCambiado;
		_Inca.CondorIniciado += OnCondorIniciado;
		_Inca.CondorTerminado += OnCondorTerminado;
		_Inca.CargasCondorCambiadas += OnCargasCondorCambiadas;

		OnCargasCondorCambiadas(_Inca.CargasActualesCondor);

		DibujarPiso();

		CrearDiscoInti();

		CrearPuertaFinal();

		CrearSupay();

		CrearNavegacion();

		GenerarCueva();

		// Se coloca al inca en el Centro del bloque
		int bloqueInca = BloqueInca;
		CentrarIncaEnSala(bloqueInca);
	}

	private void CentrarIncaEnSala(int bloque)
	{
		Vector2I centro = _bloques[bloque].GetCenter();
		_Inca.GlobalPosition = IndiceMapaAPosicionMundo(centro);
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (!OS.IsDebugBuild())
		{
			return;
		}

		if (@event.IsActionPressed("debug_regenerar"))
		{
			GenerarCueva();
		}

		if (@event.IsActionPressed("debug_oscuridad"))
		{
			_oscuridad.Visible = !_oscuridad.Visible;
		}

		if (@event.IsActionPressed("debug_colocar_disco"))
		{
			_puertaFinal.DebugColocarDisco();
		}
	}

	private void PintarMuroPerimetral()
	{
		Godot.Collections.Array<Vector2I> perimetro = new Godot.Collections.Array<Vector2I>();

		// fila superior e inferior
		for (int columna = 0; columna <= LaberintoConfig.Grilla.Ancho - 1; columna++)
		{
			perimetro.Add(new Vector2I(columna, 0));
			perimetro.Add(new Vector2I(columna, LaberintoConfig.Grilla.Alto - 1));
		}

		// columna izquierda y derecha
		for (int fila = 1; fila < LaberintoConfig.Grilla.Alto - 1; fila++)
		{
			perimetro.Add(new Vector2I(0, fila));
			perimetro.Add(new Vector2I(LaberintoConfig.Grilla.Ancho - 1, fila));
		}

		_Muros.SetCellsTerrainConnect(perimetro, LaberintoConfig.Muro.TerrainSet,
		LaberintoConfig.Muro.Terrain, true);
	}

	private void DibujarPiso()
	{
		int indice;
		int sourceId;

		for (int fila = 0; fila < LaberintoConfig.Grilla.Alto; fila++)
		{
			for (int columna = 0; columna < LaberintoConfig.Grilla.Ancho; columna++)
			{
				indice = _rng.RandiRange(0, LaberintoConfig.Piso.Variantes.Length - 1);
				sourceId = LaberintoConfig.Piso.Variantes[indice];
				_Piso.SetCell(new Vector2I(columna, fila), sourceId, new Vector2I(0, 0));
			}
		}
	}

	private void DibujarMurosInterior()
	{
		Godot.Collections.Array<Vector2I> muros = new Godot.Collections.Array<Vector2I>();

		// Del _mapa, tomo las coordenadas de los muros
		for (int fila = 0; fila < _mapa.GetLength(0); fila++)
		{
			for (int columna = 0; columna < _mapa.GetLength(1); columna++)
			{
				if (_mapa[fila, columna] == Celda.Muro)
				{
					muros.Add(new Vector2I(columna + 1, fila + 1));
				}
			}
		}

		// Renderizo los muros en el juego
		_Muros.SetCellsTerrainConnect(muros, LaberintoConfig.Muro.TerrainSet,
		LaberintoConfig.Muro.Terrain, true);

	}

	private List<List<Vector2I>> EncontrarRegiones(Celda[,] mapa, Celda tipoCelda)
	{
		List<List<Vector2I>> regiones = new List<List<Vector2I>>();
		bool[,] visitado = new bool[mapa.GetLength(0), mapa.GetLength(1)];

		for (int fila = 0; fila < mapa.GetLength(0); fila++)
		{
			for (int columna = 0; columna < mapa.GetLength(1); columna++)
			{
				if (mapa[fila, columna] == tipoCelda && !visitado[fila, columna])
				{
					regiones.Add(FloodFill(fila, columna, mapa, visitado, tipoCelda));
				}
			}
		}

		return regiones;

	}

	private List<Vector2I> FloodFill(int fila, int columna, Celda[,] mapa, bool[,] visitado, Celda tipoCelda)
	{
		List<Vector2I> region = new List<Vector2I>();
		Queue<Vector2I> cola = new Queue<Vector2I>();

		// marco la posición de la matriz como visitado
		visitado[fila, columna] = true;

		// encolo la posición de la matriz
		cola.Enqueue(new Vector2I(columna, fila));

		// agrego la posición a la region
		region.Add(new Vector2I(columna, fila));

		while (cola.Count > 0)
		{
			// recorro la cola mientras tenga algún elemento
			Vector2I vectorActual = cola.Dequeue();

			// valido cada uno de los vecinos: arriba, abajo, derecha, izquierda
			for (int mvto = 1; mvto < 5; mvto++)
			{
				int filaVecino = 0;
				int columnaVecino = 0;

				switch (mvto)
				{
					case 1: // arriba
						filaVecino = vectorActual.Y - 1;
						columnaVecino = vectorActual.X;
						break;
					case 2: // abajo
						filaVecino = vectorActual.Y + 1;
						columnaVecino = vectorActual.X;
						break;
					case 3: // derecha
						filaVecino = vectorActual.Y;
						columnaVecino = vectorActual.X + 1;
						break;
					case 4: // izquierda
						filaVecino = vectorActual.Y;
						columnaVecino = vectorActual.X - 1;
						break;
				}

				if (filaVecino >= 0 && filaVecino < mapa.GetLength(0) &&
				columnaVecino >= 0 && columnaVecino < mapa.GetLength(1)
				&& mapa[filaVecino, columnaVecino] == tipoCelda
				&& !visitado[filaVecino, columnaVecino])
				{
					// lo marco como visitado
					visitado[filaVecino, columnaVecino] = true;

					// lo encolo
					cola.Enqueue(new Vector2I(columnaVecino, filaVecino));

					// lo agrego a la región
					region.Add(new Vector2I(columnaVecino, filaVecino));
				}
			}

		}

		return region;
	}

	public Vector2I PosicionMundoAIndiceMapa(Vector2 posicionMundo)
	{
		float tileX = posicionMundo.X / (_Piso.TileSet.TileSize.X * _Piso.Scale.X);
		float tileY = posicionMundo.Y / (_Piso.TileSet.TileSize.Y * _Piso.Scale.Y);

		int columnaMapa = (int)tileX - 1;
		int filaMapa = (int)tileY - 1;

		return new Vector2I(columnaMapa, filaMapa);
	}

	private Vector2 IndiceMapaAPosicionMundo(Vector2I indiceMapa)
	{
		// De índice de mapa a celda de TileMapLayer se le agrega (1,1) ya que mapa no considera los límites.
		Vector2I celdaTile = indiceMapa + Vector2I.One;
		// centro del tile, sin escala
		Vector2 posicionLocal = _Piso.MapToLocal(celdaTile);
		// Aplica escala y posición => píxeles de mundo.
		return _Piso.ToGlobal(posicionLocal);
	}

	private List<int> CortesValidos(Rect2I bloque, Rect2I? ancla, Vector2I.Axis eje)
	{
		List<int> cortes = [];
		int min = LaberintoConfig.Bloque.TamanoMinimo;

		if (ancla is Rect2I a && bloque.Encloses(a))
		{
			int bordeInicio = a.Position[(int)eje] - bloque.Position[(int)eje];
			int bordeFin = a.End[(int)eje] - bloque.Position[(int)eje];

			if (bordeInicio >= min && bordeInicio <= bloque.Size[(int)eje] - min)
			{
				cortes.Add(bordeInicio);
			}

			if (bordeFin >= min && bordeFin <= bloque.Size[(int)eje] - min)
			{
				cortes.Add(bordeFin);
			}
		}
		else
		{
			for (int pos = min; pos <= bloque.Size[(int)eje] - min; pos++)
			{
				cortes.Add(pos);
			}
		}

		return cortes;
	}

	private void Particionar(Rect2I bloque, Rect2I? ancla, List<Rect2I> resultado)
	{

		// el factor de proporción que define si un bloque es muy ancho o muy alto
		float factorProporcion = LaberintoConfig.Bloque.FactorProporcion;

		List<int> cortesHorizontales = CortesValidos(bloque, ancla, Vector2I.Axis.Y);
		List<int> cortesVerticales = CortesValidos(bloque, ancla, Vector2I.Axis.X);

		bool puedeCortarHorizontal = cortesHorizontales.Count > 0;
		bool puedeCortarVertical = cortesVerticales.Count > 0;

		// Sin cortes válidos en ningún eje (por tamaño mínimo o por la ancla): el bloque queda como sala
		if (!puedeCortarHorizontal && !puedeCortarVertical)
		{
			resultado.Add(bloque);
			return;
		}

		// se elije eje a cortar
		bool cortarVertical;
		if (puedeCortarVertical && !puedeCortarHorizontal)
		{
			cortarVertical = true;
		}
		else if (puedeCortarHorizontal && !puedeCortarVertical)
		{
			cortarVertical = false;
		}
		else if (bloque.Size.X > bloque.Size.Y * factorProporcion)
		{
			// muy ancho
			cortarVertical = true;
		}
		else if (bloque.Size.Y > bloque.Size.X * factorProporcion)
		{
			// muy alto
			cortarVertical = false;
		}
		else
		{
			cortarVertical = _rng.Randf() < 0.5f;
		}

		// Cortar
		int puntoDeCorte;
		Rect2I bloqueA;
		Rect2I bloqueB;
		if (cortarVertical) // parto el ancho (Size.X)
		{
			puntoDeCorte = cortesVerticales[_rng.RandiRange(0, cortesVerticales.Count - 1)];

			bloqueA = new Rect2I(
				bloque.Position, new Vector2I(puntoDeCorte, bloque.Size.Y)
				);

			bloqueB = new Rect2I(new Vector2I(bloque.Position.X + puntoDeCorte,
			bloque.Position.Y), new Vector2I(bloque.Size.X - puntoDeCorte, bloque.Size.Y));
		}
		else // corte horizontal, parto el alto
		{
			puntoDeCorte = cortesHorizontales[_rng.RandiRange(0, cortesHorizontales.Count - 1)];

			bloqueA = new Rect2I(
				bloque.Position, new Vector2I(bloque.Size.X, puntoDeCorte)
				);

			bloqueB = new Rect2I(new Vector2I(bloque.Position.X,
			bloque.Position.Y + puntoDeCorte), new Vector2I(bloque.Size.X, bloque.Size.Y - puntoDeCorte));
		}

		// Recursivo: cada mitad se vuelve a partir mientras tenga cortes válidos
		Particionar(bloqueA, ancla, resultado);
		Particionar(bloqueB, ancla, resultado);
	}

	private void CerrarBloque(Rect2I bloque)
	{
		for (int fila = bloque.Position.Y; fila < bloque.End.Y; fila++)
		{
			for (int columna = bloque.Position.X; columna < bloque.End.X; columna++)
			{
				bool esBorde = fila < bloque.Position.Y + LaberintoConfig.Muro.GrosorBorde || fila >= bloque.End.Y - LaberintoConfig.Muro.GrosorBorde
				|| columna < bloque.Position.X + LaberintoConfig.Muro.GrosorBorde || columna >= bloque.End.X - LaberintoConfig.Muro.GrosorBorde;
				_mapa[fila, columna] = esBorde ? Celda.Muro : Celda.Piso;
			}
		}
	}

	private List<PuertaPosible> BuscarPuertas(List<Rect2I> bloques)
	{
		List<PuertaPosible> puertasPosibles = [];

		for (int bloqueAindex = 0; bloqueAindex < bloques.Count; bloqueAindex++)
		{
			for (int bloqueBindex = 0; bloqueBindex < bloques.Count; bloqueBindex++)
			{
				if (bloqueAindex == bloqueBindex) { continue; }
				PuertaPosible? resultado;

				resultado = BuscarPuertaHorizontal(bloques[bloqueAindex], bloques[bloqueBindex], bloqueAindex, bloqueBindex);
				if (resultado is PuertaPosible puertaH) { puertasPosibles.Add(puertaH); }

				resultado = BuscarPuertaVertical(bloques[bloqueAindex], bloques[bloqueBindex], bloqueAindex, bloqueBindex);
				if (resultado is PuertaPosible puertaV) { puertasPosibles.Add(puertaV); }

			}
		}

		return puertasPosibles;

	}


	private PuertaPosible? BuscarPuertaHorizontal(Rect2I izquierdo, Rect2I derecho, int bloquesIndiceIzquierdo, int bloquesIndiceDerecho)
	{

		int ultimaColumnaIzquierdo = izquierdo.End.X - 1;
		int primeraColumnaDerecho = derecho.Position.X;

		int primeraFilaIzquierdo = izquierdo.Position.Y;
		int ultimaFilaIzquierdo = izquierdo.End.Y - 1;

		int primeraFilaDerecho = derecho.Position.Y;
		int ultimaFilaDerecho = derecho.End.Y - 1;

		// Se tocan?

		if (ultimaColumnaIzquierdo + 1 != primeraColumnaDerecho) { return null; }
		// Filas en comun
		int inicioComun = Math.Max(primeraFilaIzquierdo, primeraFilaDerecho);
		int finComun = Math.Min(ultimaFilaIzquierdo, ultimaFilaDerecho);

		// Filas válidas para una puerta
		int primeraValida = inicioComun + LaberintoConfig.Muro.GrosorBorde;
		int ultimaValida = finComun - LaberintoConfig.Muro.GrosorBorde;

		// ¿Cabe la puerta?
		int cantidadValidas = ultimaValida - primeraValida + 1;
		if (cantidadValidas < LaberintoConfig.Bloque.AnchoPuerta) { return null; }

		int primeraColumnaMuro = izquierdo.End.X - LaberintoConfig.Muro.GrosorBorde;

		return new PuertaPosible(bloquesIndiceIzquierdo, bloquesIndiceDerecho, PuertaOrientacion.Horizontal, primeraValida, ultimaValida, primeraColumnaMuro);
	}

	private PuertaPosible? BuscarPuertaVertical(Rect2I arriba, Rect2I abajo, int bloquesIndiceArriba, int bloquesIndiceAbajo)
	{

		int ultimaFilaArriba = arriba.End.Y - 1;
		int primeraFilaAbajo = abajo.Position.Y;

		int primeraColumnaArriba = arriba.Position.X;
		int ultimaColumnaArriba = arriba.End.X - 1;

		int primeraColumnaAbajo = abajo.Position.X;
		int ultimaColumnaAbajo = abajo.End.X - 1;

		// Se tocan?

		if (ultimaFilaArriba + 1 != primeraFilaAbajo) { return null; }

		// Columnas en comun
		int inicioComun = Math.Max(primeraColumnaArriba, primeraColumnaAbajo);
		int finComun = Math.Min(ultimaColumnaArriba, ultimaColumnaAbajo);

		// Columnas válidas para una puerta
		int primeraValida = inicioComun + LaberintoConfig.Muro.GrosorBorde;
		int ultimaValida = finComun - LaberintoConfig.Muro.GrosorBorde;

		// ¿Cabe la puerta?
		int cantidadValidas = ultimaValida - primeraValida + 1;
		if (cantidadValidas < LaberintoConfig.Bloque.AnchoPuerta) { return null; }

		int primeraFilaMuro = arriba.End.Y - LaberintoConfig.Muro.GrosorBorde;

		return new PuertaPosible(bloquesIndiceArriba, bloquesIndiceAbajo, PuertaOrientacion.Vertical, primeraValida, ultimaValida, primeraFilaMuro);
	}

	private int IndiceBloqueDe(Vector2I celda)
	{
		for (int i = 0; i < _bloques.Count; i++)
		{
			Rect2I bloque = _bloques[i];
			if (bloque.Position.X <= celda.X && bloque.End.X - 1 >= celda.X && bloque.Position.Y <= celda.Y && bloque.End.Y - 1 >= celda.Y)
			{
				return i;
			}
		}
		return -1;
	}

	private void PintarPuerta(PuertaPosible puerta, int inicio, Celda valor)
	{
		for (int ancho = 0; ancho < LaberintoConfig.Bloque.AnchoPuerta; ancho++)
		{
			int pos = inicio + ancho;

			for (int linea = puerta.PrimeraLineaMuro; linea < puerta.PrimeraLineaMuro + LaberintoConfig.Muro.GrosorMuroCompartido; linea++)
			{
				if (puerta.Orientacion == PuertaOrientacion.Horizontal)
				{
					_mapa[pos, linea] = valor;
				}
				else if (puerta.Orientacion == PuertaOrientacion.Vertical)
				{
					_mapa[linea, pos] = valor;
				}
			}
		}

	}

	private void ImprimirMapa()
	{
		for (int fila = 0; fila < _mapa.GetLength(0); fila++)
		{
			string linea = "";
			for (int columna = 0; columna < _mapa.GetLength(1); columna++)
			{
				linea += _mapa[fila, columna] == Celda.Piso ? "." : "X";
			}
			GD.Print(linea);
		}
	}

	private void ConectarSalas(int bloqueInca)
	{
		// backtracker

		// Creo un arreglo de bool del tamaño de la cantidad de bloques y todos inicialmente en false
		// para marcar los bloque que ya fueron visitados por el algoritmo, adicionalmente creo una pila vacía.
		bool[] visitado = new bool[_bloques.Count];
		Stack<int> pila = new();

		// El bloque donde se encuentra el inca es agregado a la pila y se marca como bloque visitado.
		pila.Push(bloqueInca);
		visitado[bloqueInca] = true;

		while (pila.Count != 0)
		{
			// obtengo el elemento que se encuentra encima de la pila sin eliminarlo.
			int actual = pila.Peek();

			// busco en la lista de _puertasPosibles, que bloques colindan con el bloque actual para agregarlas
			// como candidatas
			List<int> candidatas = [];
			for (int p = 0; p < _puertasPosibles.Count; p++)
			{
				PuertaPosible puerta = _puertasPosibles[p];
				// valido si actual es vecina de algunos de los dos bloques con puertas vecinas
				// si no es vecina la salto por que no toca la sala actual
				if (puerta.IndiceBloqueA != actual && puerta.IndiceBloqueB != actual) { continue; }

				// Obtengo el vecino válido
				int vecino = (puerta.IndiceBloqueA == actual) ? puerta.IndiceBloqueB : puerta.IndiceBloqueA;

				// Si el vecino no fue visitado, entonces lo agrego como candidato.
				if (!visitado[vecino])
				{
					candidatas.Add(p);
				}
			}

			// Callejón sin salida: valido si existe alguna candidata en la lista
			// Si no hay candidatas, entonces retrocedo por el hilo.
			if (candidatas.Count == 0)
			{
				pila.Pop();
				continue;
			}

			// Si existen candidatas, elijo una al azar
			int posicion = _rng.RandiRange(0, candidatas.Count - 1);
			int elegida = candidatas[posicion];
			PuertaPosible puertaElegida = _puertasPosibles[elegida];

			int siguiente = (puertaElegida.IndiceBloqueA == actual) ? puertaElegida.IndiceBloqueB : puertaElegida.IndiceBloqueA;

			// Tallar y registrar
			int inicio = _rng.RandiRange(puertaElegida.PrimeraValida, puertaElegida.UltimaValida - LaberintoConfig.Bloque.AnchoPuerta + 1);
			PintarPuerta(puertaElegida, inicio, Celda.Piso);
			// Agreo al diccionario a la clave "elegida", que es el índice en _puertasPosibles, el valor "inicio" donde empieza el hueco.
			_puertasAbiertas[elegida] = inicio;

			// avanzar
			visitado[siguiente] = true;
			pila.Push(siguiente);

		}

		/*

		┌─────┬─────┬─────┐
		│  0  │  1  │  2  │
		├─────┼─────┴─────┤
		│  3  │     4     │
		└─────┴───────────┘

		[0]·····(1)·····(2)		[N] = visitada
 		:       :       :       (N) = sin visitar
		(3)·····(    4    )     ◄   = actual (Peek)

		Las puertas posibles son 0-1, 1-2, 0-3, 1-4, 2-4 y 3-4. El Inca está en la sala 0.

		Paso 1: actual = 0, candidatas: 1, 3 → el azar elige 1

		[0]═════[1]◄····(2)        pila: [0, 1]
 		:       :       :
		(3)·····(    4    )        Push(1)

		Paso 2: actual = 1, candidatas: 2, 4 → el azar elige 4

		[0]═════[1]·····(2)        pila: [0, 1, 4]
 		:       ║       :
		(3)·····[    4    ]◄       Push(4)

		Paso 3: actual = 4, candidatas: 2, 3 → el azar elige 2

		[0]═════[1]·····[2]◄       pila: [0, 1, 4, 2]
		:       ║       ║
		(3)·····[    4    ]        Push(2)

		Paso 4: actual = 2, vecinos 1 y 4 ya visitados → callejón sin salida

		[0]═════[1]·····[2]        pila: [0, 1, 4]
		:       ║       ║
		(3)·····[    4    ]◄       Pop() → retrocede por el hilo

		Paso 5: actual = 4 otra vez, candidatas: 3 → 3

		[0]═════[1]·····[2]        pila: [0, 1, 4, 3]
		:       ║       ║
		[3]◄════[    4    ]        Push(3)

		Pasos 6 a 9: todas las salas están visitadas, así que cada vuelta es callejón → Pop, Pop, Pop, Pop

		pila: [0,1,4,3] → [0,1,4] → [0,1] → [0] → [ ]   → termina el while

		Resultado final

		[0]═════[1]·····[2]
		:       ║       ║
		[3]═════[    4    ]

		*/

	}

	private List<int> ListarPuertasCerradas()
	{
		List<int> puertasCerradas = [];

		for (int p = 0; p < _puertasPosibles.Count; p++)
		{
			if (!_puertasAbiertas.ContainsKey(p))
			{
				puertasCerradas.Add(p);
			}
		}

		return puertasCerradas;
	}

	private int AbrirPuerta(int indice)
	{
		PuertaPosible puerta = _puertasPosibles[indice];
		int inicio = _rng.RandiRange(puerta.PrimeraValida, puerta.UltimaValida - LaberintoConfig.Bloque.AnchoPuerta + 1);
		PintarPuerta(puerta, inicio, Celda.Piso);
		_puertasAbiertas[indice] = inicio;

		return inicio;
	}

	private int CerrarPuerta(int indice)
	{
		PuertaPosible puerta = _puertasPosibles[indice];
		int inicio = _puertasAbiertas[indice];
		PintarPuerta(puerta, inicio, Celda.Muro);
		_puertasAbiertas.Remove(indice);

		return inicio;
	}

	private void AbrirPuertasExtra()
	{
		// Identificar las sobrantes (índices de puertas que no están abiertas)
		List<int> sobrantes = ListarPuertasCerradas();

		// Definir cuantas puertas adicionales abrir
		int puertasAdicionales = (int)(sobrantes.Count * LaberintoConfig.Bloque.PorcentajePuertasExtra);

		// Elegir sin repetir y tallar puerta
		for (int repetir = 0; repetir < puertasAdicionales; repetir++)
		{
			// Selecciono un sobrante tomando aleatoriamente su posición
			int posicion = _rng.RandiRange(0, sobrantes.Count - 1);

			// Obtengo el índice la puerta en _puertasPosibles
			int indicePuerta = sobrantes[posicion];

			// Elimino de la lista el sobrante de la puerta a trabajar
			sobrantes.RemoveAt(posicion);

			// Abro la puerta
			AbrirPuerta(indicePuerta);
		}
	}

	private void ColocarPilaresEnBloque(Rect2I bloque)
	{
		// Obtengo la zona donde podría colocar pilares, la zona debe ser más pequeña que la original en espesor del muro
		// más un margen mínimo dado
		Rect2I zona = bloque.Grow(-(LaberintoConfig.Muro.GrosorBorde + LaberintoConfig.Pilares.DistanciaMinimaPiso));

		// Si zona no tiene área entonces no hace nada
		if (!zona.HasArea())
		{
			return;
		}

		for (int fila = zona.Position.Y; fila < zona.End.Y; fila += LaberintoConfig.Pilares.Separacion)
		{
			if (_rng.Randf() < LaberintoConfig.Pilares.ProbabilidadPorFila)
			{
				int columna = _rng.RandiRange(zona.Position.X, zona.End.X - 1);
				_mapa[fila, columna] = Celda.Muro;
			}
		}

	}

	private void ColocarPilares(int bloqueInca, HashSet<int> bloquesExcluidos)
	{
		if (!LaberintoConfig.Pilares.Activo)
		{
			return;
		}

		for (int indice = 0; indice < _bloques.Count; indice++)
		{
			if (indice == bloqueInca || bloquesExcluidos.Contains(indice))
			{
				continue;
			}

			ColocarPilaresEnBloque(_bloques[indice]);
		}
	}

	private int BloqueOrigenDisco()
	{
		Vector2I celda = PosicionMundoAIndiceMapa(_discoInti.GlobalPosition);
		foreach (Vector2I desplazamiento in _desplazamientos)
		{
			Vector2I candidata = celda + desplazamiento;
			int bloque = IndiceBloqueDe(candidata);
			if (bloque != -1)
			{
				return bloque;
			}
		}

		return BloqueInca;
	}

	private void RecolocarDiscoSiCaido()
	{
		if (!_discoInti.EstaCaido)
		{
			return;
		}

		int bloqueOrigen = BloqueOrigenDisco();

		if (bloqueOrigen == -1)
		{
			GD.PushWarning($"Laberinto.RecolocarDiscoSiCaido: ni el disco ({_discoInti.GlobalPosition}) ni el Inca están en una sala. El disco se queda donde está hasta el próximo ciclo.");
			return;
		}

		int[] distancias = DistanciasDesde(bloqueOrigen);
		List<int> candidatos = [];
		for (int i = 0; i < distancias.Length; i++)
		{
			if (distancias[i] >= LaberintoConfig.Recogibles.DiscoInti.SaltosMin && distancias[i] <= LaberintoConfig.Recogibles.DiscoInti.SaltosMax)
			{
				candidatos.Add(i);
			}
		}

		if (candidatos.Count == 0)
		{
			GD.PushWarning($"Laberinto.RecolocarDiscoSiCaido: no hay salas a {LaberintoConfig.Recogibles.DiscoInti.SaltosMin}–{LaberintoConfig.Recogibles.DiscoInti.SaltosMax} saltos desde la sala {bloqueOrigen}. El disco se queda donde está hasta el próximo ciclo.");
			return;
		}

		int bloqueDestino = candidatos[_rng.RandiRange(0, candidatos.Count - 1)];

		UbicarDiscoInti(ElegirEsquinaBloque(bloqueDestino));
	}

	private void ProgramarSiguienteCiclo()
	{
		_estadoCiclo = EstadoCiclo.Calma;
		int ultimoActo = Mathf.Min(LaberintoConfig.Mutacion.CalmaMinSeg.Length, LaberintoConfig.Mutacion.CalmaMaxSeg.Length) - 1;
		int acto = Mathf.Min(_puertaFinal.TotalDiscosColocados, ultimoActo);
		_TimerMutacion.WaitTime = _rng.RandfRange(LaberintoConfig.Mutacion.CalmaMinSeg[acto], LaberintoConfig.Mutacion.CalmaMaxSeg[acto]);
		_TimerMutacion.Start();
	}

	private void OnCicloPuertas()
	{
		if (_estadoCiclo == EstadoCiclo.Calma)
		{
			_estadoCiclo = EstadoCiclo.Aviso;
			_TimerMutacion.WaitTime = LaberintoConfig.Mutacion.DuracionAviso;
			_TimerMutacion.Start();
			EmitSignal(SignalName.AvisoIniciado, _TimerMutacion.WaitTime);
			return;
		}

		if (_estadoCiclo == EstadoCiclo.Aviso)
		{
			(Dictionary<int, int> abiertas, Dictionary<int, int> cerradas) = MutarPuertas();
			Dictionary<int, int> puertasCambiadas = abiertas.Concat(cerradas).ToDictionary();

			RedibujarPuertas(puertasCambiadas.Keys);
			ActualizarNavegacion();

			// Quito de la lista las hojas de coca que ya fueron consumidas y reubico las que quedan pendientes
			_hojasCoca.RemoveAll(h => !IsInstanceValid(h));
			UbicarHojasDeCoca();
			RecolocarDiscoSiCaido();

			if (!SalasConectadas(-1))
			{
				GD.PushError("Salas no conectadas");
			}

			EmitSignal(SignalName.MutacionOcurrida);
			EmitSignal(SignalName.PuertasCambiadas, AreasPuertas(puertasCambiadas));

			ProgramarSiguienteCiclo();
		}
	}

	private bool SalasConectadas(int puertaIgnorada)
	{
		// Creo un arreglo de visitados para marcar los bloques que ya fueron visitados por la función
		bool[] visitado = new bool[_bloques.Count];

		// Creo la pila que me permitirá realizar el DFS en la lógica
		Stack<int> pila = new();

		// Empiezo con el bloque 0, para ello lo agrego a la pila y la marco como visitada
		pila.Push(0);
		visitado[0] = true;

		while (pila.Count != 0)
		{
			// Obtengo el índice del bloque actual que se encuentra encima de la pila sin eliminarlo
			int actual = pila.Peek();

			// Recorro las puertas posibles para encontrar sus vecinos con puertas abiertas
			List<int> candidatas = [];
			for (int pp = 0; pp < _puertasPosibles.Count; pp++)
			{
				PuertaPosible puerta = _puertasPosibles[pp];

				// Valido si la puerta pp toca a actual
				if (puerta.IndiceBloqueA != actual && puerta.IndiceBloqueB != actual)
				{
					continue;
				}

				// valido si la puerta pp esta abierta y no es la ignorada
				if (!_puertasAbiertas.ContainsKey(pp) || pp == puertaIgnorada)
				{
					continue;
				}

				// Obtengo al vecino valido
				int vecino = puerta.IndiceBloqueA == actual ? puerta.IndiceBloqueB : puerta.IndiceBloqueA;

				//  Si vecino no fue visitado, lo agrego como candidato
				if (!visitado[vecino])
				{
					candidatas.Add(vecino);
				}
			}

			// Callejón sin salida: si no hay candidatas, retrocedo por el hilo
			if (candidatas.Count == 0)
			{
				pila.Pop();
				continue;
			}

			// Si existen candidatas, elijo la primera
			visitado[candidatas[0]] = true;
			pila.Push(candidatas[0]);
		}

		// valido si se pudo acceder a todos los bloques, es decir si están todos conectados
		foreach (bool v in visitado)
		{
			if (!v)
			{
				return false;
			}
		}

		return true;
	}

	private (Dictionary<int, int> Abiertas, Dictionary<int, int> Cerradas) MutarPuertas()
	{
		Dictionary<int, int> abiertasEnCiclo = [];
		Dictionary<int, int> cerradasEnCiclo = [];

		List<Rect2I> areasOcupadas = [];
		areasOcupadas.Add(AreaMundoAAreaMapa(_Inca.AreaGlobal()));
		foreach (Mallqui mallqui in _mallquis)
		{
			areasOcupadas.Add(AreaMundoAAreaMapa(mallqui.AreaGlobal()));
		}

		int intercambios = Mathf.Max(1, Mathf.RoundToInt(_puertasAbiertas.Count * LaberintoConfig.Mutacion.PorcentajeCambio));

		for (int intercambio = 0; intercambio < intercambios; intercambio++)
		{
			// Puertas cerradas, excluyendo las cerradas en este ciclo
			List<int> puertasCerradas = ListarPuertasCerradas();
			puertasCerradas.RemoveAll(id => cerradasEnCiclo.ContainsKey(id));

			// Si ya no quedan puertas cerradas, corto los intercambios restantes del ciclo actual.
			if (puertasCerradas.Count == 0)
			{
				break;
			}

			// Selecciono al azar una de las puertas cerradas para abrirla.
			int indiceAbrir = puertasCerradas[_rng.RandiRange(0, puertasCerradas.Count - 1)];
			abiertasEnCiclo[indiceAbrir] = AbrirPuerta(indiceAbrir);

			// Busco puertas abiertas (excluyendo aquellas que hayan sido abiertas en el ciclo de mutación o donde haya una criatura)
			// candidatas a cerrar.
			List<int> candidatasCerrar = [];
			foreach (int key in _puertasAbiertas.Keys)
			{
				if (abiertasEnCiclo.ContainsKey(key))
				{
					continue;
				}

				if (PuertaOcupada(key, areasOcupadas))
				{
					continue;
				}

				if (!SalasConectadas(key))
				{
					continue;
				}

				candidatasCerrar.Add(key);
			}

			// Si hay candidatas a cerrar, selecciono una al azar y la cierro.
			if (candidatasCerrar.Count != 0)
			{
				int indiceCerrar = candidatasCerrar[_rng.RandiRange(0, candidatasCerrar.Count - 1)];
				cerradasEnCiclo[indiceCerrar] = CerrarPuerta(indiceCerrar);
			}
			else
			{
				// Sin candidatas: deshago la apertura para que el intercambio no ocurra
				// y la cantidad de puertas abiertas se mantenga estable.
				CerrarPuerta(indiceAbrir);
				abiertasEnCiclo.Remove(indiceAbrir);
			}
		}

		return (abiertasEnCiclo, cerradasEnCiclo);
	}

	private bool PuertaOcupada(int indicePuerta, List<Rect2I> areasOcupadas)
	{
		PuertaPosible puerta = _puertasPosibles[indicePuerta];
		int inicio = _puertasAbiertas[indicePuerta];
		Rect2I areaPuerta = AreaEnTramo(puerta, inicio, LaberintoConfig.Bloque.AnchoPuerta);

		Rect2I areaSegura = areaPuerta.Grow(LaberintoConfig.Mutacion.MargenPuertaOcupada);

		foreach (Rect2I area in areasOcupadas)
		{
			if (areaSegura.Intersects(area))
			{
				return true;
			}
		}

		return false;
	}

	private void RedibujarPuertas(IEnumerable<int> puertas)
	{
		// Repinta el tramo más un margen leyendo _mapa: una puerta cerrada ya no guarda su inicio.
		Godot.Collections.Array<Vector2I> celdasMuro = [];
		Rect2I limitesMapa = new(Vector2I.Zero, _mapa.GetLength(1), _mapa.GetLength(0));

		// Recorro cada índice de puerta que debo redibujar
		foreach (int indice in puertas)
		{
			PuertaPosible puerta = _puertasPosibles[indice];
			int largoTramo = (puerta.UltimaValida - puerta.PrimeraValida) + 1;
			Rect2I tramo = AreaEnTramo(puerta, puerta.PrimeraValida, largoTramo);
			Rect2I tramoAmpliado = tramo.Grow(LaberintoConfig.Mutacion.MargenRedibujado);
			Rect2I areaARedibujar = tramoAmpliado.Intersection(limitesMapa);

			for (int fila = areaARedibujar.Position.Y; fila < areaARedibujar.End.Y; fila++)
			{
				for (int columna = areaARedibujar.Position.X; columna < areaARedibujar.End.X; columna++)
				{
					Vector2I celda = new(columna + 1, fila + 1);
					_Muros.EraseCell(celda);

					if (_mapa[fila, columna] == Celda.Muro)
					{
						celdasMuro.Add(celda);
					}
				}
			}
		}

		// Renderizo las celdas muro en el juego
		_Muros.SetCellsTerrainConnect(celdasMuro, LaberintoConfig.Muro.TerrainSet, LaberintoConfig.Muro.Terrain, true);
	}

	private Rect2I AreaEnTramo(PuertaPosible puerta, int desde, int largo)
	{
		return puerta.Orientacion == PuertaOrientacion.Horizontal ?
		new Rect2I(puerta.PrimeraLineaMuro, desde, LaberintoConfig.Muro.GrosorMuroCompartido, largo) :
		new Rect2I(desde, puerta.PrimeraLineaMuro, largo, LaberintoConfig.Muro.GrosorMuroCompartido);
	}

	private Godot.Collections.Array<Rect2> AreasPuertas(Dictionary<int, int> puertas)
	{
		Godot.Collections.Array<Rect2> areasPuertas = [];

		// Calculo el tamaño de un tile en el mundo
		Vector2 tamanoTileMundo = _Piso.TileSet.TileSize * _Piso.Scale;

		// Calculo el área de las puertas
		foreach ((int indice, int inicio) in puertas)
		{
			PuertaPosible puerta = _puertasPosibles[indice];
			// Me devuelve un rectángulo exacto del hueco (puerta), en celdas, de _mapa
			Rect2I areaPuertaMapa = AreaEnTramo(puerta, inicio, LaberintoConfig.Bloque.AnchoPuerta);
			// Le paso la esquina superior izquierda del rectángulo - Position - y me devuelve el centro de esa celda en el Mundo
			Vector2 centro = IndiceMapaAPosicionMundo(areaPuertaMapa.Position);
			// Calculo el punto superior izquierdo restando la mitad del tamaño del tile, dado que el centro cae en la mitad de un tile
			Vector2 esquinaPx = centro - (tamanoTileMundo / 2);
			// Calculo el tamaño de la puerta
			Vector2 tamanoPx = areaPuertaMapa.Size * tamanoTileMundo;
			// Agrego el área de la puerta a la colección
			areasPuertas.Add(new Rect2(esquinaPx, tamanoPx));
		}

		return areasPuertas;
	}

	private void ColocarTotem(PackedScene escenaTotem, Vector2I celda)
	{
		Node2D totem = escenaTotem.Instantiate<Node2D>();
		AddChild(totem);
		_totems.Add(totem);
		totem.GlobalPosition = IndiceMapaAPosicionMundo(celda);
		_ocupantes.Add(celda, Ocupante.Totem);
	}

	private int[] DistanciasDesde(int bloqueOrigen)
	{
		int[] distancias = new int[_bloques.Count];
		Array.Fill(distancias, -1);
		Queue<int> cola = new();

		// Agrego el bloqueOrigen como primer elemento de la cola y le asigno distancia cero
		cola.Enqueue(bloqueOrigen);
		distancias[bloqueOrigen] = 0;

		// Loop hasta que la cola este vacía
		while (cola.Count != 0)
		{
			// Obtengo el primer elemento de la cola
			int actual = cola.Dequeue();

			for (int pp = 0; pp < _puertasPosibles.Count; pp++)
			{
				PuertaPosible puerta = _puertasPosibles[pp];

				// Valido que la puerta pp toque a actual
				if (puerta.IndiceBloqueA != actual && puerta.IndiceBloqueB != actual)
				{
					continue;
				}

				// Valido que haya una puerta que conecta a los dos bloques de puerta posible
				if (!_puertasAbiertas.ContainsKey(pp))
				{
					continue;
				}

				// Obtengo el vecino de actual
				int vecino = puerta.IndiceBloqueA == actual ? puerta.IndiceBloqueB : puerta.IndiceBloqueA;

				// Si vecino no fue visitado, se aumenta la distancia en 1 y se encola vecino
				if (distancias[vecino] == -1)
				{
					distancias[vecino] = distancias[actual] + 1;
					cola.Enqueue(vecino);
				}
			}
		}

		return distancias;
	}

	private HashSet<int> ElegirBloquesTotemWiracocha(int bloqueInca)
	{
		// Obtengo el número de totems que voy a colocar - mínimo 1
		int cantidadDeTotems = Mathf.Max(1, Mathf.RoundToInt(_bloques.Count * LaberintoConfig.Sagrados.Wiracocha.PorcentajeSalas));

		// Diccionario que contendrá el indice del bloque con sus distancias
		Dictionary<int, int[]> distanciasPorTotem = [];
		List<int> bloquesCandidatosBase = [];

		// Obtengo las distancias al inca de cada bloque
		int[] distanciasInca = DistanciasDesde(bloqueInca);

		// Filtro por el primer criterio: distanciasInca >= Min, los que cumplen el criterio los almaceno en la lista bloquesCandidatosBase
		for (int di = 0; di < distanciasInca.Length; di++)
		{
			if (distanciasInca[di] >= LaberintoConfig.Sagrados.Wiracocha.DistanciaMinima)
			{
				bloquesCandidatosBase.Add(di);
			}
		}

		for (int t = 0; t < cantidadDeTotems; t++)
		{
			List<int> bloquesCandidatos = [];

			// Por cada candidato base
			foreach (int bcb in bloquesCandidatosBase)
			{
				// Si es el primer totem a colocar y el bloque candidato base (bcb) supera la distancia máxima permitida, se descarta.
				if (distanciasPorTotem.Count == 0 && distanciasInca[bcb] > LaberintoConfig.Sagrados.Wiracocha.DistanciaMaxima)
				{
					continue;
				}

				bool muyCerca = false;
				// Si ya hay, al menos, un totem colocado, se excluyen aquellos bloques candidatos base que se encuentren a una distancia menor a Separación.
				foreach (int[] distanciasTotem in distanciasPorTotem.Values)
				{
					if (distanciasTotem[bcb] < LaberintoConfig.Sagrados.Wiracocha.SeparacionMinima)
					{
						muyCerca = true;
						break;
					}
				}

				if (muyCerca)
				{
					continue;
				}

				bloquesCandidatos.Add(bcb);
			}

			if (bloquesCandidatos.Count == 0)
			{
				GD.Print($"Tótems Wiracocha: bloques asignados {distanciasPorTotem.Count} de {cantidadDeTotems}");
				break;
			}

			int elegido = bloquesCandidatos[_rng.RandiRange(0, bloquesCandidatos.Count - 1)];
			distanciasPorTotem[elegido] = DistanciasDesde(elegido);
		}

		return [..distanciasPorTotem.Keys];
	}

	private void ColocarTotemsWiracocha(HashSet<int> bloquesTotemWiracocha)
	{
		foreach (int idBloque in bloquesTotemWiracocha)
		{
			ColocarTotem(EscenaTotemWiracocha, _bloques[idBloque].GetCenter());
		}
	}

	private void OnIncaMurio()
	{
		GetTree().ReloadCurrentScene();
	}

	private List<int> ElegirBloquesHojasCoca(int cantidad)
	{
		// Creo el arreglo de índices de los bloques
		int[] indices = [.. Enumerable.Range(0, _bloques.Count)];

		// Me aseguro que cantidad nunca sea mayor que la cantidad de salas existentes
		int cantidadReal = Mathf.Min(cantidad, indices.Length);

		Barajar(indices);

		return [.. indices[..cantidadReal]];
	}

	private Vector2I ElegirEsquinaBloque(int indiceBloque, Vector2I? excluida = null)
	{
		Rect2I piso = _bloques[indiceBloque].Grow(-LaberintoConfig.Muro.GrosorBorde);
		Vector2I[] esquinas = [.. new []
		{
			piso.Position,
			new Vector2I(piso.End.X - 1, piso.Position.Y),
			new Vector2I(piso.Position.X, piso.End.Y - 1),
			piso.End - Vector2I.One
		}
		.Where(esquina => esquina != excluida)];

		Vector2I[] elegibles = [.. esquinas.Where(esquina => !_ocupantes.ContainsKey(esquina))];

		if (elegibles.Length == 0)
		{
			elegibles = [.. esquinas.Where(esquina => _ocupantes.TryGetValue(esquina, out Ocupante ocupante) && ocupante.PermiteSuperponer())];

			if (elegibles.Length == 0)
			{
				throw new InvalidOperationException($"En el bloque {indiceBloque}, no quedan esquinas disponibles que permitan superponerse");
			}

			GD.PushWarning($"Bloque {indiceBloque}: las {esquinas.Length} esquinas están ocupadas; se encimará con otro objeto.");
		}

		return elegibles[_rng.RandiRange(0, elegibles.Length - 1)];
	}

	private void CrearHojasDeCoca(int cantidad)
	{
		for (int c = 0; c < cantidad; c++)
		{
			HojaCoca hojaDeCoca = EscenaHojaCoca.Instantiate<HojaCoca>();
			hojaDeCoca.Curacion = _rng.RandfRange(LaberintoConfig.Recogibles.HojaDeCoca.CuracionMinima, LaberintoConfig.Recogibles.HojaDeCoca.CuracionMaxima);
			AddChild(hojaDeCoca);
			_hojasCoca.Add(hojaDeCoca);
		}
	}

	private void UbicarHojasDeCoca()
	{
		List<int> bloques = ElegirBloquesHojasCoca(_hojasCoca.Count);

		// Limpia ocupantes de las Hojas de Coca antiguas
		List<Vector2I> celdasViejas = [.. _ocupantes
			.Where(kvp => kvp.Value == Ocupante.HojaCoca)
			.Select(kvp => kvp.Key)];

		foreach (Vector2I celdaVieja in celdasViejas)
		{
			_ocupantes.Remove(celdaVieja);
		}

		for (int i = 0; i < _hojasCoca.Count; i++)
		{
			Vector2I celda = ElegirEsquinaBloque(bloques[i]);
			_ocupantes.Add(celda, Ocupante.HojaCoca);
			_hojasCoca[i].GlobalPosition = IndiceMapaAPosicionMundo(celda);
		}
	}

	private Mallqui ColocarMallqui(Vector2I celda)
	{
		Mallqui mallqui = EscenaMallqui.Instantiate<Mallqui>();
		mallqui.Inicializar(this, _Inca);
		AddChild(mallqui);
		mallqui.GlobalPosition = IndiceMapaAPosicionMundo(celda);
		_mallquis.Add(mallqui);
		return mallqui;
	}

	private void ColocarMallquis(int bloqueInca, HashSet<int> bloquesTotemWiracocha)
	{
		int cantMallquis = Mathf.Max(1, Mathf.RoundToInt(_bloques.Count * LaberintoConfig.Criaturas.Mallqui.PorcentajeSalas));

		// Recorro los bloques en orden aleatorio para repartir los Mallquis por todo el mapa
		List<int> indices = [.. Enumerable.Range(0, _bloques.Count)];
		Barajar(indices);

		foreach (int b in indices)
		{
			if (b == bloqueInca || bloquesTotemWiracocha.Contains(b))
			{
				continue;
			}

			Vector2I celda = _bloques[b].GetCenter();

			if (_mapa[celda.Y, celda.X] != Celda.Piso)
			{
				continue;
			}

			ColocarMallqui(celda);

			cantMallquis--;
			if (cantMallquis == 0)
			{
				break;
			}
		}
	}

	private void CrearNavegacion()
	{
		_navegacion = new AStarGrid2D();
		_navegacion.Region = new Rect2I(0, 0, _mapa.GetLength(1), _mapa.GetLength(0));
		_navegacion.DiagonalMode = AStarGrid2D.DiagonalModeEnum.Never;
		_navegacion.Update();
	}

	private bool EsCeldaLibre(Vector2I celda)
	{
		bool filaValida = celda.Y >= 0 && celda.Y < _mapa.GetLength(0);
		bool columnaValida = celda.X >= 0 && celda.X < _mapa.GetLength(1);

		bool bloqueadaPorOcupante = _ocupantes.TryGetValue(celda, out Ocupante ocupante) && ocupante.EsObstaculo();

		return filaValida && columnaValida && _mapa[celda.Y, celda.X] != Celda.Muro && !bloqueadaPorOcupante;
	}

	private void ActualizarNavegacion()
	{
		for (int fila = 0; fila < _mapa.GetLength(0); fila++)
		{
			for (int columna = 0; columna < _mapa.GetLength(1); columna++)
			{
				Vector2I celda = new(columna, fila);
				bool esObstaculo = !EsCeldaLibre(celda);
				_navegacion.SetPointSolid(celda, esObstaculo);
			}
		}
		EmitSignal(SignalName.NavegacionActualizada);
	}

	/// <summary>
	/// Calcula la ruta más corta entre dos posiciones del mundo usando la grilla de navegación,
	/// evitando muros, pilares y tótems.
	/// </summary>
	/// <param name="desde">Posición de origen, en coordenadas del mundo.</param>
	/// <param name="hasta">Posición de destino, en coordenadas del mundo.</param>
	/// <returns>
	/// Los centros de cada celda de la ruta, en coordenadas del mundo, empezando por la celda de origen.
	/// Si el origen o el destino caen en una celda no transitable (por ejemplo, un cuerpo pegado a un muro
	/// o sobre una puerta que se cerró), se usa en su lugar la vecina transitable más cercana.
	/// Devuelve un arreglo vacío si no hay ninguna celda transitable cerca del origen o del destino,
	/// o si no existe camino entre ellos.
	/// </returns>
	public Vector2[] CalcularRuta(Vector2 desde, Vector2 hasta)
	{
		Vector2I origen = PosicionMundoAIndiceMapa(desde);
		Vector2I destino = PosicionMundoAIndiceMapa(hasta);

		if (CeldaTransitableCercana(origen) is not Vector2I origenValido)
		{
			return [];
		}

		if (CeldaTransitableCercana(destino) is not Vector2I destinoValido)
		{
			return [];
		}

		Godot.Collections.Array<Vector2I> celdas = _navegacion.GetIdPath(origenValido, destinoValido);

		Vector2[] ruta = new Vector2[celdas.Count];

		for (int i = 0; i < celdas.Count; i++)
		{
			ruta[i] = IndiceMapaAPosicionMundo(celdas[i]);
		}

		return ruta;
	}

	private Vector2I? CeldaTransitableCercana(Vector2I celda)
	{
		foreach (Vector2I desplazamiento in _desplazamientos)
		{
			Vector2I candidata = celda + desplazamiento;
			if (EsTransitable(candidata))
			{
				return candidata;
			}
		}

		return null;
	}

	private bool EsTransitable(Vector2I celda) => _navegacion.IsInBounds(celda.X, celda.Y) && !_navegacion.IsPointSolid(celda);

	public bool EsPosicionTransitable(Vector2 posicionMundo) => EsTransitable(PosicionMundoAIndiceMapa(posicionMundo));

	private Rect2I AreaMundoAAreaMapa(Rect2 areaMundo)
	{
		Vector2I inicio = PosicionMundoAIndiceMapa(areaMundo.Position);
		Vector2I fin = PosicionMundoAIndiceMapa(areaMundo.End);
		return new Rect2I(inicio, fin - inicio + Vector2I.One);
	}

	public Vector2 ElegirDestinoPatrulla(Vector2 desde, int distanciaMin, int distanciaMax)
	{
		int bloqueOrigen = IndiceBloqueDe(PosicionMundoAIndiceMapa(desde));

		if (bloqueOrigen == -1)
		{
			return desde;
		}

		int[] distancias = DistanciasDesde(bloqueOrigen);

		List<int> candidatos = [];
		List<int> candidatosAlternativos = [];

		for (int i = 0; i < distancias.Length; i++)
		{
			if (distancias[i] >= distanciaMin && distancias[i] <= distanciaMax)
			{
				// i corresponde al índice de un bloque en _bloques
				candidatos.Add(i);
			}

			if (distancias[i] != -1 && i != bloqueOrigen)
			{
				candidatosAlternativos.Add(i);
			}
		}

		if (candidatos.Count == 0 && candidatosAlternativos.Count == 0)
		{
			return desde;
		}

		if (candidatos.Count == 0)
		{
			candidatos = candidatosAlternativos;
		}

		int indiceBloque = candidatos[_rng.RandiRange(0, candidatos.Count - 1)];
		Rect2I bloque = _bloques[indiceBloque];
		Rect2I bloqueInterior = bloque.Grow(-LaberintoConfig.Muro.GrosorBorde);

		List<Vector2I> transitables = [];
		for (int y = bloqueInterior.Position.Y; y < bloqueInterior.End.Y; y++)
		{
			for (int x = bloqueInterior.Position.X; x < bloqueInterior.End.X; x++)
			{
				Vector2I celda = new(x, y);
				if (EsTransitable(celda))
				{
					transitables.Add(celda);
				}
			}
		}

		if (transitables.Count == 0)
		{
			return desde;
		}

		Vector2I destino = transitables[_rng.RandiRange(0, transitables.Count - 1)];

		return IndiceMapaAPosicionMundo(destino);
	}

	public Vector2 ElegirPuntoEmergencia(Vector2 posicionTomado)
	{
		Vector2I celda = PosicionMundoAIndiceMapa(posicionTomado);
		int bloque = IndiceBloqueDe(celda);
		Vector2I esquina = ElegirEsquinaBloque(bloque, celda);
		return IndiceMapaAPosicionMundo(esquina);
	}

	private void Barajar<T>(IList<T> elementos)
	{
		// Algoritmo Fisher-Yates
		for (int i = 0; i < elementos.Count; i++)
		{
			int j = _rng.RandiRange(i, elementos.Count - 1);
			(elementos[j], elementos[i]) = (elementos[i], elementos[j]);
		}
	}

	private void CrearDiscoInti()
	{
		_discoInti = EscenaDiscoInti.Instantiate<DiscoInti>();
		_discoInti.Inicializar(this);
		_Inca.AccionDeCombate += OnAccionDeCombate;
		AddChild(_discoInti);
	}

	private void OnAccionDeCombate()
	{
		_discoInti.Soltar();
	}

	private void CrearSupay()
	{
		_supay = EscenaSupay.Instantiate<Supay>();
		_supay.Inicializar(this, _Inca, _discoInti);
		_supay.EmersionIniciada += _CamaraInca.OnGolpeIniciado;
		_supay.EmersionIniciada += _Inca.OnSupayEmergio;
		_supay.Hundido += OnSupayHundido;
		AddChild(_supay);
	}

	private void UbicarDiscoInti(Vector2I celda)
	{
		List<Vector2I> celdasViejas = [.. _ocupantes
			.Where(kvp => kvp.Value == Ocupante.DiscoInti)
			.Select(kvp => kvp.Key)];

		foreach (Vector2I celdaVieja in celdasViejas)
		{
			_ocupantes.Remove(celdaVieja);
		}

		// Indexador en vez de Add: aquí sí se permite sobrescribir. ElegirEsquinaBloque solo
		// devuelve una celda ocupada si su ocupante PermiteSuperponer() (hoy, solo HojaCoca).
		// El disco tiene prioridad porque es el objetivo del juego; la hoja sigue en la escena,
		// solo pierde su registro en _ocupantes.
		_ocupantes[celda] = Ocupante.DiscoInti;
		_discoInti.Ubicar(IndiceMapaAPosicionMundo(celda));
	}

	private void OnDiscoColocado(int colocados)
	{
		_contadorDiscos.Actualizar(colocados);
		_supay.AjustarNivel(colocados);
		_Inca.AgregarCargaCondor();

		if (_supay.EstaFueraDeEscena)
		{
			CallDeferred(MethodName.GenerarCueva);
		}
		else
		{
			_regeneracionPendiente = true;
		}
	}

	private void OnPuertaAbierta()
	{
		_contadorDiscos.Actualizar(_puertaFinal.TotalDiscos);
		_puertaFinal.HabilitarPaso();
	}

	private void CrearPuertaFinal()
	{
		_puertaFinal = EscenaPuertaFinal.Instantiate<PuertaFinal>();
		AddChild(_puertaFinal);
		_puertaFinal.Inicializar(_discoInti);
		_puertaFinal.DiscoColocado += OnDiscoColocado;
		_puertaFinal.Abierta += OnPuertaAbierta;
		_puertaFinal.IncaCruzo += OnIncaCruzo;
	}

	private List<int> ColumnasLibresPuertaFinal(int indiceBloque)
	{
		Rect2I piso = _bloques[indiceBloque].Grow(-LaberintoConfig.Muro.GrosorBorde);
		HashSet<int> columnasProhibidas = [];
		List<int> columnasLibres = [];

		foreach (PuertaPosible pp in _puertasPosibles)
		{
			if (pp.Orientacion == PuertaOrientacion.Vertical && pp.IndiceBloqueB == indiceBloque)
			{
				for (int colValida = pp.PrimeraValida; colValida <= pp.UltimaValida; colValida++)
				{
					columnasProhibidas.Add(colValida);
				}
			}
		}

		for (int colBloque = piso.Position.X; colBloque <= piso.End.X - 1; colBloque++)
		{
			if (!columnasProhibidas.Contains(colBloque))
			{
				columnasLibres.Add(colBloque);
			}
		}

		return columnasLibres;
	}

	private int ElegirBloqueLejano(int bloqueOrigen, HashSet<int> excluidos)
	{
		int[] distancias = DistanciasDesde(bloqueOrigen);
		int distanciaMaxima = distancias.Max();
		int umbral = Mathf.CeilToInt(distanciaMaxima * LaberintoConfig.Sagrados.PuertaFinal.FraccionLejana);

		List<int> bloquesCandidatos = [];
		List<int> bloquesAlternativos = [];

		for (int i = 0; i < distancias.Length; i++)
		{
			if (distancias[i] == -1 || excluidos.Contains(i))
			{
				continue;
			}

			if (distancias[i] >= umbral)
			{
				bloquesCandidatos.Add(i);
			}
			else
			{
				bloquesAlternativos.Add(i);
			}
		}

		if (bloquesCandidatos.Count == 0 && bloquesAlternativos.Count == 0)
		{
			// No hay bloque que cumpla las condiciones.
			GD.PushWarning("No existe bloque lejano que cumpla las condiciones");
			return bloqueOrigen;
		}

		if (bloquesCandidatos.Count == 0)
		{
			bloquesCandidatos = bloquesAlternativos;
		}

		int bloqueElegido = bloquesCandidatos[_rng.RandiRange(0, bloquesCandidatos.Count - 1)];

		return bloqueElegido;
	}

	private Vector2I ElegirCeldaPuertaFinal(int indiceBloque)
	{
		Rect2I piso = _bloques[indiceBloque].Grow(-LaberintoConfig.Muro.GrosorBorde);
		List<int> columnasLibres = ColumnasLibresPuertaFinal(indiceBloque);
		int columnaElegida = columnasLibres[_rng.RandiRange(0, columnasLibres.Count - 1)];
		int primeraFila = piso.Position.Y;
		return new Vector2I(columnaElegida, primeraFila);
	}

	private void UbicarPuertaFinal(int indiceBloque)
	{
		Vector2I celda = ElegirCeldaPuertaFinal(indiceBloque);
		_puertaFinal.GlobalPosition = IndiceMapaAPosicionMundo(celda);
		_ocupantes.Add(celda, Ocupante.PuertaFinal);
	}

	private int ElegirBloquePuertaFinal(int bloqueInca, HashSet<int> bloquesTotemWiracocha)
	{
		HashSet<int> sinColumnasLibres = [];
		for (int i = 0; i < _bloques.Count; i++)
		{
			if (ColumnasLibresPuertaFinal(i).Count == 0)
			{
				sinColumnasLibres.Add(i);
			}
		}

		HashSet<int> excluidos = [bloqueInca, ..bloquesTotemWiracocha, ..sinColumnasLibres];

		return ElegirBloqueLejano(bloqueInca, excluidos);
	}

	private int ElegirBloqueDiscoInti(int bloqueInca, int bloquePuertaFinal)
	{
		HashSet<int> excluidos = [bloqueInca, bloquePuertaFinal];
		return ElegirBloqueLejano(bloquePuertaFinal, excluidos);
	}

	private void LiberarNodos<T>(List<T> nodos) where T : Node
	{
		foreach (T nodo in nodos)
		{
			if (GodotObject.IsInstanceValid(nodo))
			{
				nodo.QueueFree();
			}
		}

		nodos.Clear();
	}

	private void LimpiarCueva()
	{
		LiberarNodos(_mallquis);
		LiberarNodos(_totems);
		LiberarNodos(_hojasCoca);
		_ocupantes.Clear();
		_Muros.Clear();
	}

	private void GenerarCueva()
	{
		LimpiarCueva();

		_puertasAbiertas = [];
		PintarMuroPerimetral();

		Rect2I? ancla = null;

		if (_bloques is { Count: > 0 })
		{
			int bloqueIncaAnterior = BloqueInca;

			if (bloqueIncaAnterior >= 0)
			{
				ancla = _bloques[bloqueIncaAnterior];
			}
			else
			{
				GD.PushWarning($"GenerarCueva: el Inca en {_Inca.GlobalPosition} no está en ningún bloque; se regenera sin ancla.");
			}
		}

		_bloques = [];
		Particionar(new Rect2I(new Vector2I(0, 0), new Vector2I(_mapa.GetLength(1), _mapa.GetLength(0))), ancla, _bloques);

		foreach (var bloque in _bloques)
		{
			CerrarBloque(bloque);
		}

		_puertasPosibles = BuscarPuertas(_bloques);

		int bloqueInca = BloqueInca;

		ConectarSalas(bloqueInca);

		AbrirPuertasExtra();

		Vector2I posIncaMapa = PosicionMundoAIndiceMapa(_Inca.GlobalPosition);
		if (_mapa[posIncaMapa.Y, posIncaMapa.X] == Celda.Muro)
		{
			CentrarIncaEnSala(bloqueInca);
			GD.PushWarning($"GenerarCueva: el Inca quedó dentro de un muro en la celda {posIncaMapa}; se mueve al centro de su sala.");
		}

		// Calcula en que bloques se colocarán los tótems de Wiracocha
		HashSet<int> bloquesTotemWiracocha = ElegirBloquesTotemWiracocha(bloqueInca);

		ColocarPilares(bloqueInca, bloquesTotemWiracocha);

		// Se colocan los tótems Wiracocha en los bloques seleccionados.
		ColocarTotemsWiracocha(bloquesTotemWiracocha);

		// Se elige la sala de la puerta final (tercio más lejano del Inca) y se coloca.
		int bloquePuertaFinal = ElegirBloquePuertaFinal(bloqueInca, bloquesTotemWiracocha);
		UbicarPuertaFinal(bloquePuertaFinal);

		// Se actualiza la navegación AStarGrid2D
		ActualizarNavegacion();

		// Se crean las hojas de coca
		CrearHojasDeCoca(Mathf.RoundToInt(_bloques.Count * LaberintoConfig.Recogibles.HojaDeCoca.PorcentajeSalas));
		UbicarHojasDeCoca();

		// Se elige la sala del disco inti (tercio más lejano de la puerta final) y se coloca.
		int bloqueDiscoInti = ElegirBloqueDiscoInti(bloqueInca, bloquePuertaFinal);
		UbicarDiscoInti(ElegirEsquinaBloque(bloqueDiscoInti));

		ColocarMallquis(bloqueInca, bloquesTotemWiracocha);

		// Alerta - no debe existir cuartos sin acceso
		int cantidadRegiones = EncontrarRegiones(_mapa, Celda.Piso).Count;
		if (cantidadRegiones != 1)
		{
			GD.PushError($"Regiones de piso: {cantidadRegiones}, se rompió la conectividad.");
		}

		DibujarMurosInterior();

		// Si se regenera durante el aviso, la mutación pendiente se cancela: cerrar temblor y polvo
		if (_estadoCiclo == EstadoCiclo.Aviso)
		{
			EmitSignal(SignalName.MutacionOcurrida);
		}

		ProgramarSiguienteCiclo();
	}

	private void OnSupayHundido()
	{
		if (!_regeneracionPendiente)
		{
			return;
		}

		_regeneracionPendiente = false;
		CallDeferred(MethodName.GenerarCueva);
	}

	private void OnIncaCruzo()
	{
		_cartelVictoria.Show();
		GetTree().Paused = true;
	}

	private void OnEnfriamientoPumaCambiado(float progreso)
	{
		_indicadorPuma.Actualizar(progreso);
	}

	private void OnCondorIniciado()
	{
		_oscuridad.Visible = false;
		_CamaraInca.AlejarVistaCondor();
	}

	private void OnCondorTerminado()
	{
		_oscuridad.Visible = true;
		_CamaraInca.AcercarVistaCondor();
	}

	private void OnCargasCondorCambiadas(int cargas)
	{
		_indicadorCondor.Actualizar(cargas);
	}
}
