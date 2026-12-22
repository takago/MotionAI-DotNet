static void Need(bool ok,string msg){if(!ok)throw new Exception(msg);}

// Presentation settings round trip independently of credentials and renderer.
var viewDir=Path.Combine(Path.GetTempPath(),"motionai-view-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(viewDir);
try {
    string cfg=Path.Combine(viewDir,"avatar.json");File.WriteAllText(cfg,"private fixture");
    var view=MotionAI.DotNet.Avatar.AvatarViewSettings.Load(cfg,true,out string warning);
    Need(warning==""&&view.Distance==2.5f&&view.Height==1.4f,"StereoKit view defaults");
    Need(view.ShowGrid&&view.GridSize==20,"floor grid defaults");
    var grid=MotionAI.DotNet.Avatar.AvatarFloorGrid.Build(20);
    Need(grid.Length==42&&grid.Count(l=>l.Kind==2)==2&&grid.Count(l=>l.Kind==1)==8,"one-meter grid and axis emphasis");
    Need(grid.All(l=>(l.X1==l.X2&&Math.Abs(l.Z2-l.Z1)==20)||(l.Z1==l.Z2&&Math.Abs(l.X2-l.X1)==20)),"grid geometry");
    Need(MotionAI.DotNet.Avatar.AvatarFloorGrid.Build(10).Length==22&&MotionAI.DotNet.Avatar.AvatarFloorGrid.Build(40).Length==82,"grid sizes");
    File.WriteAllText(MotionAI.DotNet.Avatar.AvatarViewSettings.PathFor(cfg),"{\"distance\":2.1}");
    var legacy=MotionAI.DotNet.Avatar.AvatarViewSettings.Load(cfg,false,out warning);
    Need(warning==""&&legacy.ShowGrid&&legacy.GridSize==20,"old view file grid defaults");
    view.Distance=2.1f;view.Yaw=-45;view.KeyLight=.6f;view.ShowGrid=false;view.GridSize=40;view.Save(cfg);
    var loaded=MotionAI.DotNet.Avatar.AvatarViewSettings.Load(cfg,false,out warning);
    Need(warning==""&&loaded.Distance==2.1f&&loaded.Yaw==-45&&loaded.KeyLight==.6f&&!loaded.ShowGrid&&loaded.GridSize==40,"shared view settings");
    loaded.Ambient=3;loaded.GridSize=999;loaded.Save(cfg);
    Need(loaded.GridSize==40,"bounded grid size");
    Need(MotionAI.DotNet.Avatar.AvatarViewSettings.Load(cfg,true,out warning).Ambient==1,"view limits and replacement");
    Need(File.ReadAllText(cfg)=="private fixture","connection config unchanged");
    File.WriteAllText(MotionAI.DotNet.Avatar.AvatarViewSettings.PathFor(cfg),"invalid");
    Need(MotionAI.DotNet.Avatar.AvatarViewSettings.Load(cfg,false,out warning).Distance==3.2f&&warning.Length>0,"invalid view fallback");
} finally { Directory.Delete(viewDir,true); }
Console.WriteLine("AvatarViewSettings PASS");
