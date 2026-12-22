using System.Numerics;
using Herculan.Engine.Numerics;
using Herculan.Engine.Render;
using Herculan.Es2.Sim;

namespace Herculan.Es2.Scene;

/// <summary>
/// Blends continuous render poses between the last two 60 Hz ticks so the picture can run at display
/// FPS. Sim state is never written. This is HERCULAN's own presentation path.
/// </summary>
internal sealed class RenderPoseInterpolator {
	/// <summary>A jump larger than this, in render metres, is treated as a teleport and snapped.</summary>
	private const float TeleportMetres = 120f;

	private Dictionary<object, Matrix4x4> _previous = new();
	private Dictionary<object, Matrix4x4> _current = new();
	private CameraPose _previousCamera;
	private CameraPose _currentCamera;
	private bool _havePoses;
	private bool _haveCamera;
	private int _viewKey;

	/// <summary>Identity of a gun hanging off a machine, stable across transient rebuilds.</summary>
	internal readonly record struct WeaponPoseKey(MechObject Mech, WeaponMount Mount);

	/// <summary>Identity of one posed node of one object.</summary>
	internal readonly record struct NodePoseKey(SimObject Subject, int TransformId);

	private readonly record struct CameraPose(Vec3i Position, int Yaw, int Pitch, int Roll);

	/// <summary>
	/// After a committed tick, moves the last current poses to previous and captures the new ones.
	/// </summary>
	public void Capture(MissionScene scene, WorldDrawItems world, Camera camera, int viewKey) {
		(_previous, _current) = (_current, _previous);
		_current.Clear();

		foreach (var sceneObject in scene.Objects) {
			var sim = sceneObject.Object;
			if (sim.Removed) {
				continue;
			}

			_current[sim] = WorldScale.ToRenderMatrix(sim.WorldFrame);
		}

		foreach (var (subject, transformId, _) in world.PosedParts) {
			_current[new NodePoseKey(subject, transformId)] = MissionScene.PosedTransformOf(subject, transformId);
		}

		foreach (var projectile in scene.World.Projectiles) {
			_current[projectile] = WorldScale.ToRenderMatrix(projectile.Frame);
		}

		foreach (var rocket in scene.World.RocketsInFlight) {
			_current[rocket] = WorldScale.ToRenderMatrix(rocket.Frame);
		}

		foreach (var piece in scene.World.Effects.DebrisInFlight) {
			_current[piece] = WorldScale.ToRenderMatrix(piece.WorldTransform);
		}

		foreach (var pod in scene.World.DropPods) {
			_current[pod] = WorldScale.ToRenderMatrix(pod.WorldTransform);
		}

		foreach (var sceneObject in scene.Objects) {
			if (sceneObject.Object is not MechObject mech || mech.AwaitingDeployment) {
				continue;
			}

			foreach (var mount in mech.Weapons.Mounts) {
				_current[new WeaponPoseKey(mech, mount)] = WorldScale.ToRenderMatrix(mount.ModelFrame(mech));
			}
		}

		_previousCamera = _currentCamera;
		_currentCamera = new CameraPose(camera.Position, camera.Yaw, camera.Pitch, camera.Roll);
		bool viewChanged = _haveCamera && viewKey != _viewKey;
		_viewKey = viewKey;
		_havePoses = true;
		_haveCamera = true;
		if (!_previous.Any() || viewChanged) {
			_previous = new Dictionary<object, Matrix4x4>(_current);
			_previousCamera = _currentCamera;
		}
	}

	/// <summary>
	/// Writes blended transforms onto this frame's draw items and camera. Does not touch
	/// <see cref="SimWorld"/>.
	/// </summary>
	public void Apply(WorldDrawItems world, TransientDrawItems transient, Camera camera, float alpha,
			bool snap, bool blendCamera) {
		if (!_havePoses) {
			return;
		}

		float t = snap ? 1f : Math.Clamp(alpha, 0f, 1f);

		foreach (var (sceneObject, item) in world.Movers) {
			item.Transform = PoseOf(sceneObject.Object, item.Transform, t);
		}

		foreach (var (subject, transformId, item) in world.PosedParts) {
			item.Transform = PoseOf(new NodePoseKey(subject, transformId), item.Transform, t);
		}

		foreach (var item in transient.Items) {
			if (item.PoseKey is { } key) {
				item.Transform = PoseOf(key, item.Transform, t);
			}
		}

		transient.ApplySpritePoses((key, current) => PoseOf(key, current, t));

		if (blendCamera && _haveCamera) {
			BlendCamera(camera, t);
		}
	}

	/// <summary>Drops history so the next capture snaps.</summary>
	public void Reset() {
		_previous.Clear();
		_current.Clear();
		_havePoses = false;
		_haveCamera = false;
	}

	private Matrix4x4 PoseOf(object key, Matrix4x4 fallback, float alpha, bool translationOnly = false) {
		if (!_current.TryGetValue(key, out var current)) {
			return fallback;
		}

		if (alpha >= 1f || !_previous.TryGetValue(key, out var previous) || Teleported(previous, current)) {
			return current;
		}

		if (alpha <= 0f) {
			return previous;
		}

		return translationOnly ? BlendTranslation(previous, current, alpha) : Blend(previous, current, alpha);
	}

	private void BlendCamera(Camera camera, float alpha) {
		if (alpha >= 1f || Teleported(
				WorldScale.ToRender(_previousCamera.Position),
				WorldScale.ToRender(_currentCamera.Position))) {
			camera.Position = _currentCamera.Position;
			camera.Yaw = _currentCamera.Yaw;
			camera.Pitch = _currentCamera.Pitch;
			camera.Roll = _currentCamera.Roll;
			return;
		}

		if (alpha <= 0f) {
			camera.Position = _previousCamera.Position;
			camera.Yaw = _previousCamera.Yaw;
			camera.Pitch = _previousCamera.Pitch;
			camera.Roll = _previousCamera.Roll;
			return;
		}

		camera.Position = new Vec3i(
			Lerp(_previousCamera.Position.X, _currentCamera.Position.X, alpha),
			Lerp(_previousCamera.Position.Y, _currentCamera.Position.Y, alpha),
			Lerp(_previousCamera.Position.Z, _currentCamera.Position.Z, alpha));
		camera.Yaw = (_previousCamera.Yaw + (int)(BinaryAngle.Delta(_previousCamera.Yaw, _currentCamera.Yaw) * alpha))
			& 0xffff;
		camera.Pitch = (_previousCamera.Pitch
			+ (int)(BinaryAngle.Delta(_previousCamera.Pitch, _currentCamera.Pitch) * alpha)) & 0xffff;
		camera.Roll = (_previousCamera.Roll
			+ (int)(BinaryAngle.Delta(_previousCamera.Roll, _currentCamera.Roll) * alpha)) & 0xffff;
	}

	internal static Matrix4x4 Blend(in Matrix4x4 from, in Matrix4x4 to, float alpha) {
		var rotationFrom = Quaternion.CreateFromRotationMatrix(from);
		var rotationTo = Quaternion.CreateFromRotationMatrix(to);
		var blended = Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(rotationFrom, rotationTo, alpha));
		blended.Translation = Vector3.Lerp(from.Translation, to.Translation, alpha);
		return blended;
	}

	private static Matrix4x4 BlendTranslation(in Matrix4x4 from, in Matrix4x4 to, float alpha) {
		var blended = to;
		blended.Translation = Vector3.Lerp(from.Translation, to.Translation, alpha);
		return blended;
	}

	private static bool Teleported(in Matrix4x4 from, in Matrix4x4 to) =>
		Vector3.Distance(from.Translation, to.Translation) > TeleportMetres;

	private static bool Teleported(Vector3 from, Vector3 to) =>
		Vector3.Distance(from, to) > TeleportMetres;

	private static int Lerp(int from, int to, float alpha) =>
		from + (int)((to - from) * alpha);
}
