using System.Numerics;
using Herculan.Engine.Gl;
using Herculan.Engine.Numerics;
using Herculan.Engine.Render;
using Herculan.Es2.Sim;
using Herculan.Es2.Terrain;
using HercWorks.Help.Html;

namespace Herculan.Es2.Render;

/// <summary>
/// One plant standing on the terrain. This is HERCULAN's own scatter, not a retail feature:
/// Earthsiege 2 draws no flora.
/// </summary>
/// <param name="Species">Which card of the theater kit this plant wears.</param>
/// <param name="X">World X of the plant's foot.</param>
/// <param name="Y">World Y of the plant's foot.</param>
/// <param name="Z">World Z of the plant's foot, on the ground.</param>
/// <param name="YawBam">Heading of the first card, in BAM.</param>
/// <param name="Width">Card width in world units.</param>
/// <param name="Height">Card height in world units.</param>
/// <param name="CellX">The terrain cell the plant stands in.</param>
/// <param name="CellY">The terrain cell the plant stands in.</param>
public readonly record struct FloraPlant(int Species, int X, int Y, int Z, int YawBam, int Width, int Height,
	int CellX, int CellY);

/// <summary>
/// The plants of one terrain cell, filed and drawn together.
/// </summary>
public sealed class FloraCellBatch {
	internal FloraCellBatch(int cellX, int cellY, Vec3i position, int radius, MeshVertex[] mesh) {
		CellX = cellX;
		CellY = cellY;
		Position = position;
		Radius = radius;
		Mesh = mesh;
		Entry = new DrawEntry(this) {
			Tag = ObjectTypeTag.Debris,
			Position = position,
			FilingRadius = radius,
			ShapeRadius = radius,
		};
	}

	/// <summary>The cell's column.</summary>
	public int CellX { get; }

	/// <summary>The cell's row.</summary>
	public int CellY { get; }

	/// <summary>The cell centre the batch is filed from.</summary>
	public Vec3i Position { get; }

	/// <summary>Half a cell, so the batch files under its own cell.</summary>
	public int Radius { get; }

	/// <summary>The crossed cards, already in render space.</summary>
	public MeshVertex[] Mesh { get; }

	/// <summary>The filing entry the draw table keeps for this cell.</summary>
	public DrawEntry Entry { get; }
}

/// <summary>
/// A theater's flora kit and the plants scattered for one loaded zone.
///
/// <para>This is HERCULAN's own path, not a retail feature. Placement follows Perlin habitat and
/// clump noise seeded by the zone and the theater, so the same mission grows the same patches and
/// the simulation's random stream is left alone. Plants have no collision and do not enter the
/// simulation.</para>
/// </summary>
public sealed class TerrainFloraField {
	/// <summary>How many species cards a kit holds.</summary>
	public const int SpeciesCount = 5;

	/// <summary>Card width in the generated atlas, in texels.</summary>
	public const int CardWidth = 64;

	/// <summary>Card height in the generated atlas, in texels.</summary>
	public const int CardHeight = 128;

	internal TerrainFloraField(byte[] atlas, int atlasWidth, int atlasHeight, IReadOnlyList<FloraPlant> plants,
			IReadOnlyList<FloraCellBatch> batches) {
		Atlas = atlas;
		AtlasWidth = atlasWidth;
		AtlasHeight = atlasHeight;
		Plants = plants;
		Batches = batches;
	}

	/// <summary>The kit atlas, RGBA8, cards left to right.</summary>
	public byte[] Atlas { get; }

	/// <summary>Atlas width in texels.</summary>
	public int AtlasWidth { get; }

	/// <summary>Atlas height in texels.</summary>
	public int AtlasHeight { get; }

	/// <summary>Every plant scattered for this zone.</summary>
	public IReadOnlyList<FloraPlant> Plants { get; }

	/// <summary>One batch per cell that holds at least one plant.</summary>
	public IReadOnlyList<FloraCellBatch> Batches { get; }
}

/// <summary>
/// Scatters theater flora over a loaded zone and builds the card meshes that draw it.
/// Habitat patches stay sparse enough that a 256-cell urban zone files a few thousand cell
/// batches a frame, not one batch for nearly every cell.
/// </summary>
public static class TerrainFlora {
	/// <summary>The steepest ground a plant stands on, matching the HERC slope limit of about 45°.</summary>
	public const int MinGroundNormalZ = 0x5aa;

	/// <summary>
	/// The folder replacement cards are read from: <c>ENHANCED\flora\{bank}</c> beside the
	/// executable, or under the install. See <see cref="EnhancedAssets"/>.
	/// </summary>
	/// <param name="installRoot">The install folder.</param>
	/// <param name="bankName">The theater bank's base name.</param>
	public static string ReplacementFolder(string installRoot, string bankName) =>
		EnhancedAssets.FindDirectory(installRoot, "flora", bankName)
			?? Path.Combine(installRoot, EnhancedAssets.FolderName, "flora", bankName);

	/// <summary>
	/// Scatters the theater's plants over open ground. The Moon theater grows nothing.
	/// </summary>
	/// <param name="grid">The loaded zone, after pads and structure flattening.</param>
	/// <param name="theaterIndex">The theater, 0 urban through 4 moon.</param>
	/// <param name="bankName">The theater bank's base name, which names the kit.</param>
	/// <param name="zoneIndex">The zone number, mixed into the placement hash.</param>
	/// <param name="keepOut">Circles that stay clear, in world units. See <see cref="KeepOutOf"/>.</param>
	/// <param name="installRoot">The install folder replacement cards are looked for under.</param>
	public static TerrainFloraField Scatter(HeightGrid grid, int theaterIndex, string bankName, int zoneIndex,
			IEnumerable<(int X, int Y, int Radius)> keepOut, string? installRoot) {
		var atlas = BuildAtlas(bankName, installRoot);
		if (theaterIndex == 4) {
			return new TerrainFloraField(atlas.Pixels, atlas.Width, atlas.Height, [], []);
		}

		var blocked = keepOut.ToArray();
		var plants = new List<FloraPlant>();
		var noise = new FloraNoise(zoneIndex * 9176 + theaterIndex * 433 + 19);
		float cell = grid.CellSize;
		float threshold = HabitatThreshold(theaterIndex);
		for (int cellY = 0; cellY < grid.Height; cellY++) {
			for (int cellX = 0; cellX < grid.Width; cellX++) {
				int material = grid.MaterialIndexAt(cellX, cellY);
				if (material is < 0 or > 1) {
					continue;
				}

				int cx = (cellX << grid.CellSizeShift) + grid.CellSize / 2;
				int cy = (cellY << grid.CellSizeShift) + grid.CellSize / 2;
				float cover = CoverAt(noise, cx, cy, cell);
				if (cover < threshold) {
					continue;
				}

				uint cellHash = Hash(zoneIndex, theaterIndex, cellX, cellY, 0);
				int maxCount = PlantCount(theaterIndex, cellHash);
				int count = 1 + (int)((maxCount - 1) * (cover - threshold) / Math.Max(1f - threshold, 0.01f));
				for (int slot = 0; slot < count; slot++) {
					uint hash = Hash(zoneIndex, theaterIndex, cellX, cellY, slot + 1);
					int x = (cellX << grid.CellSizeShift) + (int)(hash % (uint)grid.CellSize);
					int y = (cellY << grid.CellSizeShift) + (int)((hash >> 10) % (uint)grid.CellSize);
					if (CoverAt(noise, x, y, cell) < threshold + 0.03f) {
						continue;
					}

					if (grid.SurfaceNormalAt(x, y) is not { } normal || normal.Z < MinGroundNormalZ) {
						continue;
					}

					if (IsKeptOut(x, y, blocked)) {
						continue;
					}

					int species = PickSpecies(theaterIndex, SpeciesRoll(noise, x, y, cell, hash));
					var (width, height) = SizeOf(species, hash);
					plants.Add(new FloraPlant(species, x, y, grid.HeightAtWorld(x, y),
						(int)((hash >> 4) & 0x3ff), width, height, cellX, cellY));
				}
			}
		}

		return new TerrainFloraField(atlas.Pixels, atlas.Width, atlas.Height, plants, BuildBatches(grid, plants));
	}

	/// <summary>
	/// Builds one mesh per occupied cell, with each plant as two crossed cards.
	/// </summary>
	/// <param name="grid">The zone the plants stand on.</param>
	/// <param name="plants">The scattered plants.</param>
	public static IReadOnlyList<FloraCellBatch> BuildBatches(HeightGrid grid, IReadOnlyList<FloraPlant> plants) {
		var batches = new List<FloraCellBatch>();
		foreach (var group in plants.GroupBy(plant => (plant.CellX, plant.CellY))) {
			var vertices = new List<MeshVertex>(group.Count() * 12);
			foreach (var plant in group) {
				AppendPlant(vertices, plant);
			}

			int cellSize = grid.CellSize;
			int cx = (group.Key.CellX << grid.CellSizeShift) + cellSize / 2;
			int cy = (group.Key.CellY << grid.CellSizeShift) + cellSize / 2;
			batches.Add(new FloraCellBatch(group.Key.CellX, group.Key.CellY,
				new Vec3i(cx, cy, grid.HeightAtWorld(cx, cy)), cellSize / 2, vertices.ToArray()));
		}

		return batches;
	}

	private static void AppendPlant(List<MeshVertex> vertices, FloraPlant plant) {
		float half = plant.Width * 0.5f;
		float yaw = plant.YawBam * (MathF.PI * 2f / 1024f);
		AppendCard(vertices, plant, yaw, half);
		AppendCard(vertices, plant, yaw + MathF.PI * 0.5f, half);
	}

	private static void AppendCard(List<MeshVertex> vertices, FloraPlant plant, float yaw, float half) {
		float dx = MathF.Cos(yaw) * half;
		float dy = MathF.Sin(yaw) * half;
		var bl = WorldScale.ToRender(plant.X - dx, plant.Y - dy, plant.Z);
		var br = WorldScale.ToRender(plant.X + dx, plant.Y + dy, plant.Z);
		var tr = WorldScale.ToRender(plant.X + dx, plant.Y + dy, plant.Z + plant.Height);
		var tl = WorldScale.ToRender(plant.X - dx, plant.Y - dy, plant.Z + plant.Height);
		float u0 = plant.Species / (float)TerrainFloraField.SpeciesCount;
		float u1 = (plant.Species + 1) / (float)TerrainFloraField.SpeciesCount;
		var normal = new Vector3(0f, 1f, 0f);
		vertices.Add(Vertex(bl, normal, u0, 1f));
		vertices.Add(Vertex(br, normal, u1, 1f));
		vertices.Add(Vertex(tr, normal, u1, 0f));
		vertices.Add(Vertex(bl, normal, u0, 1f));
		vertices.Add(Vertex(tr, normal, u1, 0f));
		vertices.Add(Vertex(tl, normal, u0, 0f));
	}

	private static MeshVertex Vertex(Vector3 position, Vector3 normal, float u, float v) =>
		new(position, normal, Vector3.One, new Vector2(u, v), textured: true);

	/// <summary>The keep-out circles of placed objects: each footprint plus a short margin.</summary>
	/// <param name="keepOut">The objects whose footprints stay clear.</param>
	public static IEnumerable<(int X, int Y, int Radius)> KeepOutOf(IEnumerable<SimObject> keepOut) =>
		keepOut.Select(subject => (subject.Position.X, subject.Position.Y,
			Radius: Math.Max(subject.ShapeRadius, 800) + 600));

	private static bool IsKeptOut(int x, int y, (int X, int Y, int Radius)[] blocked) {
		foreach (var block in blocked) {
			long dx = x - block.X;
			long dy = y - block.Y;
			if (dx * dx + dy * dy <= (long)block.Radius * block.Radius) {
				return true;
			}
		}

		return false;
	}

	private static int PlantCount(int theaterIndex, uint hash) => theaterIndex switch {
		0 => 1 + (int)(hash % 3),
		1 => 1 + (int)(hash % 2),
		2 => 1 + (int)(hash % 2),
		3 => 1,
		_ => 0,
	};

	private static float HabitatThreshold(int theaterIndex) => theaterIndex switch {
		0 => 0.52f,
		1 => 0.58f,
		2 => 0.55f,
		3 => 0.64f,
		_ => 1f,
	};

	private static float CoverAt(FloraNoise noise, int x, int y, float cell) {
		float habitat = 0.5f + 0.5f * noise.Fbm(x / (cell * 5.5f), y / (cell * 5.5f), 4);
		float clump = 0.5f + 0.5f * noise.Fbm(x / (cell * 0.42f) + 37f, y / (cell * 0.42f) - 19f, 3);
		return habitat * 0.62f + clump * 0.38f;
	}

	private static int SpeciesRoll(FloraNoise noise, int x, int y, float cell, uint hash) {
		float patch = 0.5f + 0.5f * noise.Fbm(x / (cell * 8f) + 91f, y / (cell * 8f) + 13f, 3);
		return (int)(patch * 72f) + (int)(hash % 28);
	}

	private static int PickSpecies(int theaterIndex, int roll) {
		roll %= 100;
		return theaterIndex switch {
			0 => roll < 34 ? 0 : roll < 52 ? 1 : roll < 72 ? 2 : roll < 88 ? 3 : 4,
			1 => roll < 45 ? 4 : roll < 80 ? 3 : 1,
			2 => roll < 40 ? 1 : roll < 75 ? 4 : 3,
			3 => roll < 60 ? 4 : 3,
			_ => 4,
		};
	}

	private static (int Width, int Height) SizeOf(int species, uint hash) {
		int wobble = (int)(hash % 17);
		return species switch {
			0 => (320 + wobble * 2, 360 + wobble * 2),
			1 => (300 + wobble * 2, 320 + wobble * 2),
			2 => (220 + wobble * 2, 560 + wobble * 2),
			3 => (380 + wobble * 2, 420 + wobble * 2),
			_ => (120 + wobble, 620 + wobble * 2),
		};
	}

	private static uint Hash(int zone, int theater, int cellX, int cellY, int slot) {
		unchecked {
			uint h = (uint)(zone * 374761393 + theater * 668265263 + cellX * 1274126177
				+ cellY * 1103515245 + slot * 2246822519);
			h = (h ^ (h >> 13)) * 1274126177;
			return h ^ (h >> 16);
		}
	}

	private static (byte[] Pixels, int Width, int Height) BuildAtlas(string bankName, string? installRoot) {
		int width = TerrainFloraField.CardWidth * TerrainFloraField.SpeciesCount;
		int height = TerrainFloraField.CardHeight;
		var pixels = new byte[width * height * 4];
		for (int species = 0; species < TerrainFloraField.SpeciesCount; species++) {
			byte[] card = LoadReplacement(installRoot, bankName, species)
				?? PaintCard(species, bankName);
			Blit(pixels, width, species * TerrainFloraField.CardWidth, card);
		}

		return (pixels, width, height);
	}

	private static byte[]? LoadReplacement(string? installRoot, string bankName, int species) {
		string? folder = EnhancedAssets.FindDirectory(installRoot, "flora", bankName);
		if (folder == null) {
			return null;
		}

		string path = Path.Combine(folder, $"{species:00}.png");
		if (!File.Exists(path)) {
			return null;
		}

		try {
			if (PngDecoder.Decode(File.ReadAllBytes(path), 512, out _) is not { } image) {
				return null;
			}

			return ScaleCard(image.Rgba, image.Width, image.Height);
		} catch (IOException) {
			return null;
		}
	}

	private static byte[] ScaleCard(byte[] source, int sourceWidth, int sourceHeight) {
		var dest = new byte[TerrainFloraField.CardWidth * TerrainFloraField.CardHeight * 4];
		for (int y = 0; y < TerrainFloraField.CardHeight; y++) {
			int sy = y * sourceHeight / TerrainFloraField.CardHeight;
			for (int x = 0; x < TerrainFloraField.CardWidth; x++) {
				int sx = x * sourceWidth / TerrainFloraField.CardWidth;
				int si = (sy * sourceWidth + sx) * 4;
				int di = (y * TerrainFloraField.CardWidth + x) * 4;
				dest[di] = source[si];
				dest[di + 1] = source[si + 1];
				dest[di + 2] = source[si + 2];
				dest[di + 3] = source[si + 3];
			}
		}

		return dest;
	}

	private static void Blit(byte[] atlas, int atlasWidth, int destX, byte[] card) {
		for (int y = 0; y < TerrainFloraField.CardHeight; y++) {
			int src = y * TerrainFloraField.CardWidth * 4;
			int dst = (y * atlasWidth + destX) * 4;
			Buffer.BlockCopy(card, src, atlas, dst, TerrainFloraField.CardWidth * 4);
		}
	}

	private static byte[] PaintCard(int species, string bankName) {
		var card = new byte[TerrainFloraField.CardWidth * TerrainFloraField.CardHeight * 4];
		var (stem, leaf) = Palette(species, bankName);
		switch (species) {
			case 0:
			case 1:
				PaintGrass(card, stem, leaf, species == 1);
				break;
			case 2:
				PaintWeed(card, stem, leaf);
				break;
			case 3:
				PaintScrub(card, stem, leaf);
				break;
			default:
				PaintStem(card, stem, leaf);
				break;
		}

		return card;
	}

	private static ((byte R, byte G, byte B) Stem, (byte R, byte G, byte B) Leaf) Palette(int species, string bankName) {
		bool snow = bankName is "bsnow" or "ice";
		bool volcan = bankName == "volcan";
		if (species == 1 || volcan) {
			return ((62, 48, 32), (48, 36, 24));
		}

		if (snow) {
			return ((92, 88, 78), (120, 118, 110));
		}

		return species switch {
			0 => ((78, 86, 42), (96, 102, 48)),
			2 => ((86, 78, 40), (110, 96, 46)),
			3 => ((70, 74, 40), (88, 90, 46)),
			_ => ((68, 58, 38), (84, 70, 42)),
		};
	}

	private static void PaintGrass(byte[] card, (byte R, byte G, byte B) stem, (byte R, byte G, byte B) leaf, bool burnt) {
		int blades = burnt ? 9 : 12;
		for (int i = 0; i < blades; i++) {
			int baseX = 10 + i * 4 + (i % 3);
			int top = 18 + (i * 11) % 40;
			int lean = (i % 2 == 0 ? -1 : 1) * (5 + i % 6);
			DrawBlade(card, baseX, 124, baseX + lean, top, 3, i % 2 == 0 ? stem : leaf);
		}
	}

	private static void PaintWeed(byte[] card, (byte R, byte G, byte B) stem, (byte R, byte G, byte B) leaf) {
		DrawBlade(card, 30, 124, 26, 18, 3, stem);
		DrawBlade(card, 36, 124, 42, 28, 3, stem);
		FillEllipse(card, 26, 20, 7, 6, leaf);
		FillEllipse(card, 42, 30, 6, 5, leaf);
		DrawBlade(card, 32, 70, 14, 54, 2, leaf);
		DrawBlade(card, 34, 78, 52, 62, 2, leaf);
	}

	private static void PaintScrub(byte[] card, (byte R, byte G, byte B) stem, (byte R, byte G, byte B) leaf) {
		DrawBlade(card, 32, 124, 32, 78, 3, stem);
		FillEllipse(card, 32, 58, 20, 22, leaf);
		FillEllipse(card, 18, 68, 13, 15, stem);
		FillEllipse(card, 46, 66, 14, 16, stem);
	}

	private static void PaintStem(byte[] card, (byte R, byte G, byte B) stem, (byte R, byte G, byte B) leaf) {
		DrawBlade(card, 32, 124, 28, 12, 3, stem);
		DrawBlade(card, 30, 60, 14, 44, 2, leaf);
		DrawBlade(card, 29, 40, 44, 26, 2, leaf);
	}

	private static void DrawBlade(byte[] card, int x0, int y0, int x1, int y1, int radius,
			(byte R, byte G, byte B) color) {
		int steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
		for (int i = 0; i <= steps; i++) {
			int x = x0 + (x1 - x0) * i / Math.Max(steps, 1);
			int y = y0 + (y1 - y0) * i / Math.Max(steps, 1);
			FillEllipse(card, x, y, radius, radius, color);
		}
	}

	private static void FillEllipse(byte[] card, int cx, int cy, int rx, int ry, (byte R, byte G, byte B) color) {
		for (int y = cy - ry; y <= cy + ry; y++) {
			for (int x = cx - rx; x <= cx + rx; x++) {
				if (x < 0 || y < 0 || x >= TerrainFloraField.CardWidth || y >= TerrainFloraField.CardHeight) {
					continue;
				}

				int dx = x - cx;
				int dy = y - cy;
				if (dx * dx * ry * ry + dy * dy * rx * rx > rx * rx * ry * ry) {
					continue;
				}

				int i = (y * TerrainFloraField.CardWidth + x) * 4;
				card[i] = color.R;
				card[i + 1] = color.G;
				card[i + 2] = color.B;
				card[i + 3] = 255;
			}
		}
	}
}

/// <summary>
/// Deterministic 2D Perlin noise used to group flora into habitat patches. Seeded from the zone
/// and theater so a mission always grows the same clumps.
/// </summary>
sealed class FloraNoise {
	private readonly int[] _perm = new int[512];

	public FloraNoise(int seed) {
		var order = new int[256];
		for (int i = 0; i < 256; i++) {
			order[i] = i;
		}

		uint state = (uint)seed;
		if (state == 0) {
			state = 1;
		}

		for (int i = 255; i > 0; i--) {
			state = state * 1664525u + 1013904223u;
			int j = (int)(state % (uint)(i + 1));
			(order[i], order[j]) = (order[j], order[i]);
		}

		for (int i = 0; i < 512; i++) {
			_perm[i] = order[i & 255];
		}
	}

	/// <summary>Fractal Brownian motion of <see cref="Sample"/>, about -1 to 1.</summary>
	public float Fbm(float x, float y, int octaves) {
		float sum = 0f;
		float amplitude = 1f;
		float norm = 0f;
		float frequency = 1f;
		for (int i = 0; i < octaves; i++) {
			sum += Sample(x * frequency, y * frequency) * amplitude;
			norm += amplitude;
			amplitude *= 0.5f;
			frequency *= 2f;
		}

		return sum / norm;
	}

	/// <summary>One octave of Perlin noise, about -1 to 1.</summary>
	public float Sample(float x, float y) {
		int xi = FastFloor(x) & 255;
		int yi = FastFloor(y) & 255;
		float xf = x - MathF.Floor(x);
		float yf = y - MathF.Floor(y);
		float u = Fade(xf);
		float v = Fade(yf);
		int aa = _perm[_perm[xi] + yi];
		int ab = _perm[_perm[xi] + yi + 1];
		int ba = _perm[_perm[xi + 1] + yi];
		int bb = _perm[_perm[xi + 1] + yi + 1];
		float x1 = Lerp(Grad(aa, xf, yf), Grad(ba, xf - 1f, yf), u);
		float x2 = Lerp(Grad(ab, xf, yf - 1f), Grad(bb, xf - 1f, yf - 1f), u);
		return Lerp(x1, x2, v);
	}

	private static int FastFloor(float value) => value >= 0f ? (int)value : (int)value - 1;

	private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

	private static float Lerp(float a, float b, float t) => a + (b - a) * t;

	private static float Grad(int hash, float x, float y) => (hash & 3) switch {
		0 => x + y,
		1 => -x + y,
		2 => x - y,
		_ => -x - y,
	};
}
