using HercWorks.Core.Data.File.Cfg;
using System.Numerics;
using Herculan.Engine.Gl;
using Herculan.Engine.Numerics;
using Herculan.Engine.Render;
using Herculan.Es2.Content;
using Herculan.Es2.Render;
using Herculan.Es2.Sim;

namespace Herculan.Es2.Scene;

/// <summary>
/// The draw items rebuilt every frame, because what they draw churns from tick to tick: rounds in flight, the
/// guns on every machine at their muzzle-flash cell, wreckage in the air, drop pods, the ground shapes near
/// the camera, and the billboards of shots, impacts and fires.
/// </summary>
public sealed class TransientDrawItems(MissionScene scene, SceneUploads uploads, DrawFiling filing, WorldDrawItems world) {
	// AddAtDetail's scratch, for the one transient shape it is making items for.
	private readonly Dictionary<PartDetail, int> _levelChoice = new();

	// And the BSP groups it makes for that shape's parts.
	private readonly Dictionary<BspTree, BspDrawGroup> _bspGroups = new();
	private readonly Dictionary<BspTree, Stack<BspDrawGroup>> _freeBsp = new();
	private readonly List<BspDrawGroup> _usedBsp = new();
	private readonly List<SceneItem> _itemPool = new();
	private int _itemUsed;
	private readonly List<SceneItem> _shapePool = new();
	private int _shapeUsed;
	private readonly List<SceneItem> _allItems = new();

	private Camera? _camera;
	private int _focalPixels;

	// What Refresh last built the items for, which RestoreFrameView builds them for again after a pass
	// from another camera.
	private Camera? _frameCamera;
	private int _frameFocalPixels;
	private SimulatorPreferences? _preferences;

	// The frame camera's ground shapes, kept aside while another camera's are up. Put back rather than
	// rebuilt, because a rebuild conforms every shape it takes up again.
	private readonly List<GroundShapeDraw> _frameGroundShapes = new();

	public List<SceneItem> Projectiles { get; } = new();

	/// <summary>
	/// The guns bolted to the machines on the field, rebuilt every frame for the same reason a rocket's is:
	/// which mesh a mount draws is its muzzle-flash cell, and that moves tick to tick.
	/// </summary>
	public List<SceneItem> Weapons { get; } = new();

	/// <summary>
	/// And the wreckage in the air. Same deal: a piece of debris tumbles every tick and the pool churns as pieces
	/// settle and burst, so the list is rebuilt each frame rather than kept.
	/// </summary>
	public List<SceneItem> Debris { get; } = new();

	public List<SceneItem> DropPods { get; } = new();

	/// <summary>
	/// The billboards to draw this frame: the EMP rounds in flight and every impact effect playing. Both churn
	/// from tick to tick, so the list is rebuilt each frame rather than kept — see SpriteRenderer.
	/// </summary>
	public List<SpriteBatch> Sprites { get; } = new();

	// Parallel to Sprites: the projectile a batch rides, or null for an impact or a fire, whose
	// flipbook stays discrete.
	private readonly List<object?> _spritePoseKeys = new();

	/// <summary>
	/// Every beam fired on the last tick as the tracer objects the original allocates, each with its own entry: a straight
	/// beam's spans, a chain whole. Only the painter's-order draw reads these; the per-pixel depth draw takes the tracers.
	/// </summary>
	public List<BeamSpanDraw> BeamSpans { get; } = new();

	/// <summary>
	/// Every transient item. Shots in flight ride on the end of both kept lists: they are never the player's own
	/// machine, so nothing hides them.
	/// </summary>
	public IReadOnlyList<SceneItem> Items => _allItems;

	/// <summary>This frame's items, for the camera about to draw them.</summary>
	public void Refresh(Camera camera, int focalPixels, SimulatorPreferences preferences) {
		_frameCamera = camera;
		_frameFocalPixels = focalPixels;
		_preferences = preferences;
		_camera = camera;
		_focalPixels = focalPixels;
		Recycle();
		RefreshProjectileItems();
		RefreshBeamSpans();
		RefreshDebrisItems(preferences);
		RefreshDropPodItems();
		RefreshGroundShapeItems(camera);
		RefreshWeaponItems(preferences);
		RefreshSpriteBatches();
		CollectItems();
	}

	/// <summary>
	/// The items that depend on the camera, rebuilt for a pass from a camera with its own eye and focal
	/// length — the MFD's missile camera, whose paint submits the frame again with itself as the view object
	/// (docs/retail/simulation/mfd.md, "<c>MFDMissileView</c> — mode 5"). Those are the items that carry a
	/// level of detail — rounds, wreckage and guns, after <see cref="WorldDrawItems.SelectDetail"/> has picked
	/// each machine's root for the camera, which decides the hardpoint slot each gun is painted
	/// in — and the ground shapes, which are submitted by their distance from the view object and conformed
	/// to the terrain as they are drawn. Everything keeps this frame's draw entries.
	/// <see cref="RestoreFrameView"/> puts the frame camera's back.
	/// </summary>
	/// <param name="camera">The camera, with its own eye and focal length.</param>
	/// <param name="focalPixels">The camera's focal length in pixels.</param>
	public void RefreshForView(Camera camera, int focalPixels) {
		_frameGroundShapes.Clear();
		_frameGroundShapes.AddRange(world.GroundLayer.Shapes);
		RefreshDetailItems(camera, focalPixels);
		_shapeUsed = 0;
		RefreshGroundShapeItems(camera);
		CollectItems();
	}

	/// <summary>The frame camera's items again, after a <see cref="RefreshForView"/>.</summary>
	public void RestoreFrameView() {
		if (_frameCamera is { } camera) {
			RefreshDetailItems(camera, _frameFocalPixels);
		}

		var shapes = world.GroundLayer.Shapes;
		shapes.Clear();
		shapes.AddRange(_frameGroundShapes);
		CollectItems();
	}

	private void Recycle() {
		RecycleDetail();
		_shapeUsed = 0;
	}

	private void CollectItems() {
		_allItems.Clear();
		_allItems.AddRange(Projectiles);
		_allItems.AddRange(Weapons);
		_allItems.AddRange(Debris);
		_allItems.AddRange(DropPods);
	}

	private SceneItem RentItem(GpuMesh mesh, Matrix4x4 transform, uint? texture, bool fullbright = false) {
		if (_itemUsed == _itemPool.Count) {
			_itemPool.Add(new SceneItem(mesh, transform, texture, fullbright));
		}

		var item = _itemPool[_itemUsed++];
		item.Reset(mesh, transform, texture, fullbright);
		return item;
	}

	private SceneItem RentShape(GpuMesh mesh, Matrix4x4 transform, uint? texture) {
		if (_shapeUsed == _shapePool.Count) {
			_shapePool.Add(new SceneItem(mesh, transform, texture, fullbright: true));
		}

		var item = _shapePool[_shapeUsed++];
		item.Reset(mesh, transform, texture, fullbright: true);
		item.CellQuantisedFog = true;
		return item;
	}

	private BspDrawGroup RentBsp(BspTree tree, in Matrix4x4 transform, BspDrawGroup? parent, int parentLeaf) {
		BspDrawGroup group;
		if (_freeBsp.TryGetValue(tree, out var free) && free.Count > 0) {
			group = free.Pop();
			group.PlaceAtRest(transform, parent, parentLeaf);
		} else {
			var world = transform;
			group = BspDrawGroup.AtRest(tree, () => world, parent, parentLeaf);
		}

		_usedBsp.Add(group);
		return group;
	}

	// The items that carry a level of detail, for `camera`. Rebuilding them has no effect beyond the lists.
	private void RefreshDetailItems(Camera camera, int focalPixels) {
		if (_preferences is not { } preferences) {
			return;
		}

		_camera = camera;
		_focalPixels = focalPixels;
		RecycleDetail();
		RefreshProjectileItems();
		RefreshDebrisItems(preferences);
		RefreshWeaponItems(preferences);
		RefreshDropPodItems();
	}

	// Detail items, drop pods and their BSP groups, rebuilt without touching the ground shapes
	// RestoreFrameView puts back.
	private void RecycleDetail() {
		_itemUsed = 0;
		foreach (var group in _usedBsp) {
			if (!_freeBsp.TryGetValue(group.Tree, out var free)) {
				_freeBsp[group.Tree] = free = new Stack<BspDrawGroup>();
			}

			free.Push(group);
		}

		_usedBsp.Clear();
	}

	// One transient shape's items for this frame -- a gun on its mount, a launcher round or a piece of
	// wreckage, which are rebuilt every frame rather than kept. A shape with no TSDetailPart is its one
	// mesh; one with them is its ungated pieces plus the level of each detail part TSDetailPart_Render
	// (004768bc) selects under `bias`, chosen here as the item is made because that is when the
	// original chooses it.
	//
	// A piece built under a TSBSPPart joins a group for that part, made for this one draw, whose planes
	// sit at the rest pose in front of `transform`. With `slot` the whole shape is painted in the turn
	// of that child of another group -- a weapon in its machine's hardpoint slot.
	private void AddAtDetail(List<SceneItem> into, SceneModel model, Matrix4x4 transform, int bias,
			Func<GpuMesh, SceneItem> make, (BspDrawGroup Group, int Leaf)? slot = null) {
		if (!uploads.Cells.TryGetValue(model.Key, out var pieces)) {
			if (uploads.Meshes.TryGetValue(model.Key, out var mesh)) {
				into.Add(InSlot(make(mesh)));
			}

			return;
		}

		_bspGroups.Clear();

		var eye = WorldScale.ToRender(_camera!.Position);
		_levelChoice.Clear();

		for (int i = 0; i < pieces.Length; i++) {
			var gate = model.Cells[i].Gate;
			if (gate.Detail is { } detail) {
				if (!_levelChoice.TryGetValue(detail, out int level)) {
					level = detail.Select(DetailMetrics.Distance(detail, transform, eye), _focalPixels, bias);
					_levelChoice[detail] = level;
				}

				if (level != gate.Level) {
					continue;
				}
			}

			var item = make(pieces[i]);
			if (model.Cells[i].Leaf is { } leaf) {
				if (!_bspGroups.TryGetValue(leaf.Tree, out var group)) {
					_bspGroups[leaf.Tree] = group = RentBsp(leaf.Tree, transform, slot?.Group, slot?.Leaf ?? -1);
				}

				item.BspGroup = group;
				item.BspLeaf = leaf.Index;
				item.PaintLayer = model.Cells[i].Layer;
			} else {
				InSlot(item);
			}

			into.Add(item);
		}

		SceneItem InSlot(SceneItem item) {
			if (slot is { } parent) {
				item.BspGroup = parent.Group;
				item.BspLeaf = parent.Leaf;
			}

			return item;
		}
	}

	// One item per drop pod, from whichever of the pod's two shapes it is showing: the plain root while
	// it falls, and the cell of its opening flipbook its own counter has reached once it is down. That
	// swap is Meteor_Render's own -- the original keeps the two as separate shape instances on the
	// object and draws one or the other.
	//
	// Filed by the falling root's radius whichever it shows: that is the instance the pod's vtable +0x10
	// reads.
	private void RefreshDropPodItems() {
		DropPods.Clear();

		foreach (var pod in scene.World.DropPods) {
			var model = pod.Landed
				? (pod.AnimationFrame < scene.Models.DropPodOpening.Count
					? scene.Models.DropPodOpening[pod.AnimationFrame]
					: null)
				: scene.Models.DropPod;

			if (model == null || !uploads.Meshes.TryGetValue(model.Key, out var mesh)) {
				continue;
			}

			var item = RentItem(mesh, WorldScale.ToRenderMatrix(pod.WorldTransform), uploads.TextureOf(model.Key));
			item.Filing = filing.FrameEntry(pod, ObjectTypeTag.DropPod, pod.Position, scene.Models.DropPod?.ShapeRadius ?? 0);
			item.PoseKey = pod;
			DropPods.Add(item);
		}
	}

	// One entry per ground shape within range of the camera -- the FlatObj walk at the head of
	// Scene_SubmitFrameObjects (0042841c), which submits a shape only under GroundShape.DrawRange of
	// the view object, oldest first. Each is drawn by FlatObj_Draw (0040991c), whose first act is to sit
	// the shape on the terrain under it, so the conform runs here, on exactly the shapes being drawn --
	// after its position is taken for filing, which the original's submit reads before any draw.
	//
	// The original draws a type-9 object on the spot inside its terrain cell's pass, with the ramp's
	// row count zeroed (so a textured face is a plain palette copy, fullbright) and the fade that
	// cell's quad installed (so it fogs as the ground it lies on does). Those are Fullbright and
	// CellQuantisedFog; the cell order is the renderer's, through the GroundShapeLayer.
	private void RefreshGroundShapeItems(Camera camera) {
		var groundLayer = world.GroundLayer;
		groundLayer.Shapes.Clear();

		foreach (var shape in scene.World.GroundShapes) {
			if (shape.Position.ApproxDistanceTo(camera.Position) >= GroundShape.DrawRange
				|| shape.ShapeIndex < 0 || shape.ShapeIndex >= scene.Models.GroundShapes.Count
				|| scene.Models.GroundShapes[shape.ShapeIndex] is not { Count: > 0 } cells) {
				continue;
			}

			var submitted = shape.Position;
			shape.ConformToTerrain(scene.World.Terrain);

			var model = cells[shape.Frame % cells.Count];
			if (!uploads.Meshes.TryGetValue(model.Key, out var mesh)) {
				continue;
			}

			var item = RentShape(mesh, WorldScale.ToRenderMatrix(shape.WorldFrame), uploads.TextureOf(model.Key));
			groundLayer.Shapes.Add(new GroundShapeDraw(item, submitted, shape.ShapeRadius));
		}
	}

	// One item per piece of wreckage in the air, from the shape file and root its own record names --
	// a debris table's .DTS for anything a destruction threw, and MECHWPN2.DTS for a gun knocked off its
	// hardpoint. The transform is the piece's own frame, so the tumble shows.
	//
	// Debris_Draw (00408e6c) pushes the piece's own detail bias: 0 for a table-thrown piece, HERC DETAIL's
	// for a gun -- see DebrisObject.HercDetailBias.
	private void RefreshDebrisItems(SimulatorPreferences preferences) {
		Debris.Clear();
		int hercBias = PartDetail.HercBias(preferences[Prefs.HercDetailOption]);

		foreach (var piece in scene.World.Effects.DebrisInFlight) {
			if (!scene.Models.Debris.TryGetValue(piece.ShapeLibrary, out var shapes)
				|| piece.ShapeIndex < 0 || piece.ShapeIndex >= shapes.Count
				|| shapes[piece.ShapeIndex] is not { } model) {
				continue;
			}

			uint? texture = uploads.TextureOf(model.Key);
			var transform = WorldScale.ToRenderMatrix(piece.WorldTransform);
			var entry = filing.FrameEntry(piece, ObjectTypeTag.Debris, piece.Position, model.ShapeRadius);
			AddAtDetail(Debris, model, transform, piece.HercDetailBias ? hercBias : 0,
				mesh => {
					var item = RentItem(mesh, transform, texture);
					item.Filing = entry;
					item.PoseKey = piece;
					return item;
				});
		}
	}

	// One item per fitted, visibly-mounted weapon on every machine in the scene: the model its template
	// names for the mounting code it sits at, at the cell its own flipbook has reached.
	//
	// The flipbook IS the muzzle flash — DBSIM spawns no separate effect for one. Cell zero is the gun
	// at rest; firing starts the book and WeaponMount walks it a cell a tick until it wraps. An ELF's
	// spin-up walks the same book before the first shot, which is why that weapon takes seven ticks to
	// answer its trigger.
	//
	// A gun is drawn with the machine it hangs off, and culled with it: Mech_Draw (004174c8) splices each
	// fitted weapon's shape into the machine's own before drawing it, so the guns are parts of the one
	// object the draw table files (docs/retail/rendering/mech-shape-drawing.md). That includes the skip for the
	// object the camera rides, so from inside the cockpit the player's own guns are not drawn either.
	//
	// The mount's draw slot (WeaponMount_RenderWithDetailBias (0040ded8)) pushes HERC DETAIL's TSDetailPart bias around the render.
	private void RefreshWeaponItems(SimulatorPreferences preferences) {
		Weapons.Clear();
		int bias = PartDetail.HercBias(preferences[Prefs.HercDetailOption]);

		foreach (var sceneObject in scene.Objects) {
			if (sceneObject.Object is not MechObject mech || sceneObject.Object.AwaitingDeployment) {
				continue;
			}

			foreach (var mount in mech.Weapons.Mounts) {
				if (!scene.Models.MechWeapons.TryGetValue(mount.ModelShapeIndex, out var cells)
					|| cells.Count == 0) {
					continue;
				}

				var model = cells[mount.FlashCell % cells.Count];
				uint? texture = uploads.TextureOf(model.Key);
				var transform = WorldScale.ToRenderMatrix(mount.ModelFrame(mech));

				// Lit as part of the machine it hangs off, which is how the original draws it: a mount's
				// shape is composed into the mech's own render entry, so it takes that entry's selection.
				AddAtDetail(Weapons, model, transform, bias,
					mesh => {
						var item = RentItem(mesh, transform, texture);
						item.LightSubject = mech;
						item.Filing = filing.ObjectEntry(mech);
						item.EnhancedMesh = model.EnhancedMesh;
						item.PoseKey = new RenderPoseInterpolator.WeaponPoseKey(mech, mount);
						return item;
					}, world.HardpointSlot(mech, mount));
			}
		}
	}

	// One item per live projectile, from the shape its PROJ.DAT subtype names — see
	// MissionModels.Bullets. The transform is the shot's own frame, which carries both where it is
	// and which way it is pointing, so a round is drawn nose-first along its flight.
	// Launcher rounds come out of their own table and their own shape file, and go in the same list:
	// both classes are drawn through the same vtable slot in the original.
	private void RefreshProjectileItems() {
		Projectiles.Clear();

		foreach (var projectile in scene.World.Projectiles) {
			if (scene.Models.Bullets.TryGetValue(projectile.SubtypeId, out var model)) {
				AddModel(model, projectile.Frame, ProjectileEntry(projectile), projectile);
			}
		}

		// A rocket's shape is a flipbook of geometry, not one mesh: its exhaust flame is a two-cell
		// TSCellAnimPart, and the cell is the round's own frame counter. Picking the mesh here is the
		// engine's equivalent of TSCellAnimPart_Render choosing one child.
		foreach (var rocket in scene.World.RocketsInFlight) {
			if (scene.Models.Rockets.TryGetValue(rocket.ShapeSubtypeId, out var cells) && cells.Count > 0) {
				var entry = filing.FrameEntry(rocket, ObjectTypeTag.Projectile, rocket.Position, cells[0].ShapeRadius);
				AddModel(cells[rocket.AnimationFrame % cells.Count], rocket.Frame, entry, rocket);
			}
		}

		void AddModel(SceneModel model, Transform3 frame, DrawEntry? entry, object poseKey) {
			uint? texture = uploads.TextureOf(model.Key);
			var transform = WorldScale.ToRenderMatrix(frame);

			// Fullbright, because Bullet_Draw — the vtable slot both classes are drawn through — zeroes
			// the ramp's row count around the shape render, which makes a round's textured polys a plain
			// palette copy with no light term. See SceneItem.Fullbright. The plasma round is the one
			// retail shape it shows on; every other projectile shape is untextured.
			//
			// Bias 0, because Bullet_Draw pushes none: a launcher round's detail parts are chosen by
			// projected size alone, whatever either detail setting says.
			AddAtDetail(Projectiles, model, transform, 0,
				mesh => {
					var item = RentItem(mesh, transform, texture, fullbright: true);
					item.Filing = entry;
					item.PoseKey = poseKey;
					return item;
				});
		}
	}

	// One entry per tracer object Bullet_FireBurst (0040bf74) allocates: per 5000-unit span of a straight beam, filed by
	// the span's start, and one for a chain, filed by its muzzle point. See BeamSpanDraw.
	private void RefreshBeamSpans() {
		BeamSpans.Clear();

		foreach (var tracer in scene.World.Tracers) {
			if (tracer.IsJagged) {
				BeamSpans.Add(new BeamSpanDraw(tracer, -1, filing.SpanEntry(tracer, tracer.Start)));
				continue;
			}

			for (int span = 0; span < tracer.SpanCount; span++) {
				BeamSpans.Add(new BeamSpanDraw(tracer, span, filing.SpanEntry(tracer, tracer.Span(span).From)));
			}
		}
	}

	// A bullet's entry, which its mesh and its billboards share. Null when its subtype has no shape.
	private DrawEntry? ProjectileEntry(Projectile projectile) =>
		scene.Models.Bullets.TryGetValue(projectile.SubtypeId, out var model)
			? filing.FrameEntry(projectile, ObjectTypeTag.Projectile, projectile.Position, model.ShapeRadius)
			: null;

	// The frame's billboards, from the two things that have any.
	//
	// A shot in flight draws its shape's flipbook at its own frame counter, with the shot's own frame as
	// the transform — so an EMP round's puff leans with the round, which is what the original measures
	// its rotation and its squash off (see SpriteRenderer). An impact effect draws its EXPLOS.DTS root
	// at wherever the shot landed, upright: the original never gives one a rotation.
	private void RefreshSpriteBatches() {
		Sprites.Clear();
		_spritePoseKeys.Clear();

		foreach (var projectile in scene.World.Projectiles) {
			if (scene.Models.Bullets.TryGetValue(projectile.SubtypeId, out var model)) {
				Add(model, WorldScale.ToRenderMatrix(projectile.Frame), projectile.AnimationFrame,
					ProjectileEntry(projectile), projectile);
			}
		}

		// Nothing for rockets here: ROCKETS.DTS holds no billboards at all, only geometry — see
		// SceneModelLibrary.Rocket. Their flipbook is drawn in RefreshProjectileItems.
		//
		// An effect on the hull of the machine the view camera rides is left out — see
		// ImpactEffect.HiddenFromOwnerCockpit. Which camera that is differs by pass (the missile camera
		// rides nothing), so the draw table answers it per pass: asked of the owner itself, the test says
		// whether a camera riding the owner would hide the effect.
		foreach (var effect in scene.World.Effects.ImpactEffects) {
			// Filed under its owner's cell when it has one (Explosion_GetOwnerDrawCell, 00408228), and by
			// its own position and radius otherwise.
			if (scene.Models.Explosions.TryGetValue(effect.ShapeIndex, out var model)) {
				var entry = filing.FrameEntry(effect,
					effect.ObjectClass != 0 ? ObjectTypeTag.EffectFar : ObjectTypeTag.Effect,
					effect.Position, model.ShapeRadius, effect.Owner);
				entry.HiddenWhenRidden = effect.HiddenFromOwnerCockpit(effect.Owner) ? effect.Owner : null;
				Add(model, Matrix4x4.CreateTranslation(WorldScale.ToRender(effect.Position)), effect.Frame,
					entry, poseKey: null);
			}
		}

		// A fire is the third: the same kind of billboard flipbook an impact effect is, upright at
		// wherever its owner has carried it to, and looping rather than playing once. It is always filed
		// under its owner's cell (Fire_GetOwnerDrawCell, 0046b74c).
		foreach (var fire in scene.World.Effects.Fires) {
			if (fire.ShapeIndex >= 0 && fire.ShapeIndex < scene.Models.Fires.Count
				&& scene.Models.Fires[fire.ShapeIndex] is { } model) {
				var entry = filing.FrameEntry(fire, ObjectTypeTag.Fire, fire.Position, model.ShapeRadius, fire.Owner);
				Add(model, Matrix4x4.CreateTranslation(WorldScale.ToRender(fire.Position)), fire.Frame, entry,
					poseKey: null);
			}
		}

		void Add(SceneModel model, Matrix4x4 transform, int frame, DrawEntry? entry, object? poseKey) {
			if (model.Sprites.Length == 0 || model.Atlas == null
				|| !uploads.SpriteTextures.TryGetValue(model.Key, out var texture)) {
				return;
			}

			Sprites.Add(new SpriteBatch(model.Sprites, model.Atlas, texture.Handle, transform, frame,
				entry));
			_spritePoseKeys.Add(poseKey);
		}
	}

	/// <summary>
	/// Rewrites projectile billboard transforms from interpolated poses. Impacts and fires stay on
	/// the tick they spawned.
	/// </summary>
	internal void ApplySpritePoses(Func<object, Matrix4x4, Matrix4x4> poseOf) {
		for (int i = 0; i < Sprites.Count && i < _spritePoseKeys.Count; i++) {
			if (_spritePoseKeys[i] is not { } key) {
				continue;
			}

			var batch = Sprites[i];
			Sprites[i] = batch with { Transform = poseOf(key, batch.Transform) };
		}
	}
}
