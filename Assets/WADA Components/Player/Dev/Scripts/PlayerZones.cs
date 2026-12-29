using UnityEngine;

namespace Wada
{
    // Large areas (music, river, bounds) only care about the player. On the Default layer they also
    // reported every animal, piece of scenery and other zone inside them, each physics step.
    // So zones and a small sensor on the player get their own layers, which only touch each other.
    public static class PlayerZones
    {
        const int ZoneLayer = 16; // "PlayerZone" in the Tags and Layers settings
        const int SensorLayer = 17; // "PlayerZoneSensor"

        [RuntimeInitializeOnLoadMethod( RuntimeInitializeLoadType.BeforeSceneLoad )]
        static void SetupLayers()
        {
            for ( int layer = 0; layer < 32; layer++ )
            {
                Physics.IgnoreLayerCollision( ZoneLayer, layer, layer != SensorLayer );
                Physics.IgnoreLayerCollision( SensorLayer, layer, layer != ZoneLayer );
            }
        }

        // Call from Awake of a script that reacts to the player entering its trigger colliders
        public static void Register(Component zone)
        {
            foreach ( Collider collider in zone.GetComponentsInChildren<Collider>( true ) )
            {
                if ( collider.isTrigger )
                {
                    collider.gameObject.layer = ZoneLayer;
                }
            }
        }

        // The sensor has the player's tag, so zone scripts recognise it as the player
        public static SphereCollider CreateSensor(SphereCollider playerCollider)
        {
            GameObject sensor = new GameObject( "PlayerZoneSensor" );
            sensor.layer = SensorLayer;
            sensor.tag = playerCollider.gameObject.tag;
            sensor.transform.SetParent( playerCollider.transform, false );

            SphereCollider collider = sensor.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.radius = playerCollider.radius;
            collider.center = playerCollider.center;

            return collider;
        }
    }
}
