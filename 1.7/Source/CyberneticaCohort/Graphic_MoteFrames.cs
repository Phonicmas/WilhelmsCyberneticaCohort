using System.Linq;
using UnityEngine;
using Verse;

namespace CyberneticaCohort;

//Plays the textures of a folder, in name order, once over the mote's lifetime.
public class Graphic_MoteFrames : Graphic_Collection
{
    public override Material MatSingle => subGraphics.Length > 0 ? subGraphics[0].MatSingle : BaseContent.ClearMat;

    public override void Init(GraphicRequest req)
    {
        if (ContentFinder<Texture2D>.GetAllInFolder(req.path).Any())
        {
            base.Init(req);
            return;
        }

        //The frames come from the RimDark framework; a version without them gets the vanilla shot flash instead.
        data = req.graphicData;
        path = req.path;
        color = req.color;
        colorTwo = req.colorTwo;
        drawSize = req.drawSize;
        subGraphics = [GraphicDatabase.Get<Graphic_Single>("Things/Mote/ShotFlash", req.shader, drawSize, color)];
    }

    public override void DrawWorker(Vector3 loc, Rot4 rot, ThingDef thingDef, Thing thing, float extraRotation)
    {
        if (thing is not Mote mote || subGraphics.Length == 0)
        {
            return;
        }

        var lifespan = thingDef.mote.Lifespan;
        var frame = lifespan > 0f ? Mathf.FloorToInt(mote.AgeSecs / lifespan * subGraphics.Length) : 0;
        frame = Mathf.Clamp(frame, 0, subGraphics.Length - 1);
        Graphic_Mote.DrawMote(data, subGraphics[frame].MatSingle, Color, loc, rot, thingDef, thing, 0);
    }
}
