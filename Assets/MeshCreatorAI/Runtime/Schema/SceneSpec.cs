using System;

namespace MeshCreatorAI
{
    /// <summary>
    /// Scene specification produced by an LLM and consumed by the procedural mesh builder.
    /// All dimensions are in meters unless noted. Coordinate system: Unity (X right, Y up, Z forward).
    /// Polygons live on the XZ plane and should be specified counter-clockwise.
    /// </summary>
    [Serializable]
    public class SceneSpec
    {
        public string units = "meters";
        public ExteriorSpec exterior;
        public RoomSpec[] rooms;
        public DetailSpec[] details;
    }

    [Serializable]
    public class ExteriorSpec
    {
        /// <summary>"box" (use width/depth/height) or "polygon" (use polygon[]).</summary>
        public string shape = "box";
        public float width = 10f;
        public float depth = 8f;
        public float height = 3f;
        public float wallThickness = 0.2f;
        public Vec2[] polygon;
        /// <summary>"flat" | "gable" | "none".</summary>
        public string roof = "flat";
        public float roofHeight = 0.5f;
    }

    [Serializable]
    public class RoomSpec
    {
        public string name = "room";
        public Vec2[] footprint;
        public float height = 2.8f;
        public float floorY = 0f;
        public float wallThickness = 0.12f;
        public OpeningSpec[] openings;
    }

    [Serializable]
    public class OpeningSpec
    {
        /// <summary>Index of the footprint edge: edge i goes from footprint[i] to footprint[(i+1) % N].</summary>
        public int wallIndex;
        /// <summary>"door" | "window".</summary>
        public string type = "door";
        /// <summary>Distance along the wall from its start point.</summary>
        public float offset = 1f;
        public float width = 0.9f;
        public float height = 2.1f;
        /// <summary>Sill height. 0 for a door, ~1.0 for a window.</summary>
        public float bottom = 0f;
    }

    [Serializable]
    public class DetailSpec
    {
        /// <summary>"box" | "sphere" | "cylinder".</summary>
        public string type = "box";
        public float px, py, pz;
        public float sx = 1f, sy = 1f, sz = 1f;
        public float rotationY = 0f;
    }

    /// <summary>2D point on the XZ plane.</summary>
    [Serializable]
    public class Vec2
    {
        public float x;
        public float z;
    }
}
