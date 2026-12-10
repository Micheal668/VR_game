using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LunarEscape.Tests
{
    public sealed class CoreDrillCollisionTests
    {
        private CoreDrill drill;
        private Rigidbody body;
        private ToolHand hand;
        private float previousDelta;
        private LunarTerrainLayout terrainLayout;
        private MeshCollider originalTerrain, testTerrain;
        private Mesh testTerrainMesh;
        private readonly Vector3 testPosition = new(100f, 5f, 100f);

        [UnitySetUp] public IEnumerator SetUp()
        {
            previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            yield return SceneManager.LoadSceneAsync("12_LunarStation_DayOne");
            foreach (var simulator in Object.FindObjectsByType<CollisionAwareSimulator>(FindObjectsSortMode.None))
                simulator.gameObject.SetActive(false);
            yield return null;
            yield return null;

            drill = Object.FindAnyObjectByType<CoreDrill>();
            terrainLayout = Object.FindAnyObjectByType<LunarTerrainLayout>();
            originalTerrain = terrainLayout.WalkableSurface;
            var grab = drill.Grab;
            if (grab.isSelected) grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);
            foreach (var holster in Object.FindObjectsByType<ToolHolster>(FindObjectsSortMode.None))
                if (holster.Tool == drill) holster.Socket.enabled = false;
            drill.GetComponent<ReturnFallenTool>().enabled = false;
            body = drill.GetComponent<Rigidbody>();
            body.isKinematic = false;
            body.useGravity = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.position = testPosition;
            body.rotation = Quaternion.identity;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            drill.transform.SetPositionAndRotation(testPosition, Quaternion.identity);
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            Physics.SyncTransforms();
            hand = new ToolHand();
            hand.Grab(drill);
            for (int frame = 0; frame < 12; frame++) yield return null;
            Assert.That(drill.IsHeld, Is.True);
        }

        [TearDown] public void TearDown()
        {
            if (hand != null && drill != null) hand.Release(drill);
            hand?.Dispose();
            if (terrainLayout != null && originalTerrain != null)
                terrainLayout.Configure(originalTerrain, terrainLayout.GroundVisual, terrainLayout.FlightVisual);
            if (testTerrain != null) Object.Destroy(testTerrain.gameObject);
            if (testTerrainMesh != null) Object.Destroy(testTerrainMesh);
            Time.captureDeltaTime = previousDelta;
        }

        [UnityTest] public IEnumerator DrillableGroundCannotPassThroughTheMotorOrHandle()
        {
            var site = new GameObject("Ridge drill site").AddComponent<DrillSite>();
            site.transform.position = testPosition + new Vector3(.42f, -1f, 0f);
            BuildGroundRidge(.85f);
            Physics.SyncTransforms();
            for (int frame = 0; frame < 10; frame++) yield return null;
            Assert.That(drill.Seated, Is.Null, "Even the designated terrain blocks capture when its ridge reaches the motor.");
            Assert.That(body.isKinematic, Is.False);

            // The same collider and path are allowed when the ridge only touches the lower shaft.
            var vertices = testTerrainMesh.vertices;
            for (int i = 8; i < 12; i++) vertices[i].y = .45f;
            testTerrainMesh.vertices = vertices;
            testTerrainMesh.RecalculateBounds();
            testTerrain.sharedMesh = null;
            testTerrain.sharedMesh = testTerrainMesh;
            Physics.SyncTransforms();
            for (int frame = 0; frame < 20 && drill.Seated == null; frame++) yield return null;
            Assert.That(drill.Seated, Is.SameAs(site));
        }

        [UnityTest] public IEnumerator GuideCannotCaptureAcrossWallAndRestoresPhysicsAfterLeaving()
        {
            var site = new GameObject("Collision test drill site").AddComponent<DrillSite>();
            site.transform.position = drill.Muzzle.position + Vector3.right * .32f;
            var wall = CreateWall(.16f);
            Physics.SyncTransforms();
            for (int frame = 0; frame < 10; frame++) yield return null;
            Assert.That(drill.Seated, Is.Null, "A guide within capture radius must not pull the drill through a wall.");
            Assert.That(body.isKinematic, Is.False);

            wall.enabled = false;
            Physics.SyncTransforms();
            for (int frame = 0; frame < 20 && drill.Seated == null; frame++) yield return null;
            Assert.That(drill.Seated, Is.SameAs(site), "The same unobstructed guide can capture the drill.");
            Assert.That(body.isKinematic, Is.True);
            Assert.That(drill.Grab.trackPosition || drill.Grab.trackRotation, Is.False);
            site.Advance(.05f);
            for (int frame = 0; frame < 4; frame++) yield return null;
            Assert.That(drill.Muzzle.position.y, Is.EqualTo(site.Bottom).Within(.02f), "Seated drilling still follows bore depth.");

            hand.Hand.transform.position = testPosition + Vector3.right * 1.6f;
            for (int frame = 0; frame < 20; frame++) yield return null;
            Assert.That(drill.Seated, Is.Null);
            Assert.That(body.isKinematic, Is.False);
            Assert.That(drill.Grab.trackPosition && drill.Grab.trackRotation, Is.True);
            Assert.That(body.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.ContinuousDynamic));
            Assert.That(Vector3.Distance(drill.Grab.attachTransform.position, hand.Hand.transform.position), Is.LessThan(.05f));
        }

        private BoxCollider CreateWall(float offset)
        {
            var wall = new GameObject("Drill collision test wall").AddComponent<BoxCollider>();
            wall.transform.position = testPosition + new Vector3(offset, -.4f, 0f);
            wall.size = new Vector3(.025f, 3f, 3f);
            return wall;
        }

        private void BuildGroundRidge(float height)
        {
            testTerrain = new GameObject("Designated drillable ridge ground").AddComponent<MeshCollider>();
            testTerrain.transform.position = testPosition + Vector3.down;
            testTerrainMesh = new Mesh
            {
                vertices = new[]
                {
                    new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1),
                    new Vector3(.2f, 0, -.5f), new Vector3(.22f, 0, -.5f), new Vector3(.22f, 0, .5f), new Vector3(.2f, 0, .5f),
                    new Vector3(.2f, height, -.5f), new Vector3(.22f, height, -.5f), new Vector3(.22f, height, .5f), new Vector3(.2f, height, .5f)
                },
                triangles = new[] { 0, 1, 2, 0, 2, 3, 8, 11, 10, 8, 10, 9,
                    4, 8, 9, 4, 9, 5, 4, 7, 11, 4, 11, 8, 5, 9, 10, 5, 10, 6, 7, 6, 10, 7, 10, 11 }
            };
            testTerrainMesh.RecalculateBounds();
            testTerrainMesh.RecalculateNormals();
            testTerrain.sharedMesh = testTerrainMesh;
            terrainLayout.Configure(testTerrain, terrainLayout.GroundVisual, terrainLayout.FlightVisual);
        }
    }
}
