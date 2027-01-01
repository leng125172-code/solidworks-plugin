// Small in-memory substitutes exercise the production binding code without COM.
using System;
using System.IO;
using SWOffline.Layout;
using SWOffline.Profiles;
using SolidWorks.Interop.sldworks;

namespace SolidWorks.Interop.swconst {
    enum swCustomInfoGetResult_e { swCustomInfoGetResult_NotPresent, swCustomInfoGetResult_ResolvedValue }
}
namespace SolidWorks.Interop.sldworks {
    interface IPartDoc {}
    class IModelDoc2 {
        public IModelDoc2 Extension=>this;
        public IModelDoc2 ConfigurationManager=>this;
        public IModelDoc2 ActiveConfiguration=>this;
        public string Name=>"A";
        public string PathName="";
        public bool Dirty;
        public string GetPathName()=>PathName;
        public bool GetSaveFlag()=>Dirty;
        public string DisplayTitle;
        public string GetTitle()=>DisplayTitle??Path.GetFileName(PathName);
        public void ForceRebuild3(bool top){}
        public IModelDoc2 get_CustomPropertyManager(string name)=>this;
        public int Get6(string key,bool cache,out string raw,out string value,out bool resolved,out bool linked){
            raw=value="001"; resolved=true; linked=false; return 1;
        }
    }
    class Part:IModelDoc2,IPartDoc {}
    class ISheet {
        public string GetName()=>"Sheet-1";
    }
    class IDrawingDoc:IModelDoc2 {
        public int Count=1;
        public object GetCurrentSheet()=>new ISheet();
        public IView Sheet=new IView();
        bool editing;
        public bool GetEditSheet()=>!editing;
        public int GetSheetCount()=>Count;
        public void EditTemplate()=>editing=true;
        public void EditSheet()=>editing=false;
        public IView GetFirstView()=>Sheet;
    }
    class IView {
        public string Name=>"front";
        public IModelDoc2 ReferencedDocument;
        public string ReferencedConfiguration="A";
        public IView Next;
        public IView GetNextView()=>Next;
        public INote[] Notes;
        public object[] GetNotes()=>Notes;
    }
    class INote {
        public string TagName,Name,PropertyLinkedText="$PRPSHEET:\"Code\"",Text="001";
        public double Angle;
        public double[] Box;
        public string GetText()=>Text;
        public string GetName()=>Name;
        public double[] GetExtent()=>Box;
    }
}

static class TitleBindingCases {
    internal static void Run(Action<bool,string> assert){
        var seed=Path.Combine(AppContext.BaseDirectory,"../../../../../offline/templates.json");
        var source=new ProfileStore(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).Load(seed).profiles[0];
        var p=CornerProfile.Create(source,"fixture");
        var doc=new IDrawingDoc();
        var part=new Part();
        var view=doc.Sheet.Next=new IView{ReferencedDocument=part};
        INote Field(int i){
            var m=p.fields[i];
            m.property="Code";
            var a=CornerProfile.Area(p,m);
            m.cell=new TitleCell{x=a.x+1,y=a.y+1,width=40,height=9};
            return new INote{TagName=m.target,Angle=i==0?Math.PI:0,
                Box=new[]{(a.x+2)/1000,(a.y+2)/1000,0,(a.x+12)/1000,(a.y+6)/1000,0}};
        }
        var top=Field(0);
        var bottom=Field(1);
        var extra=new INote{Text="旧值",Box=new[]{.06,.015,0,.07,.017,0}};
        doc.Sheet.Notes=new[]{top,bottom,extra};
        void Check(string error=null,bool create=false){
            try{
                if(create)TitleFields.Bind(doc,part,"A",p,true);
                else TitleFields.ReviewReopened(doc,p);
                assert(error==null,"missed "+error);
            }catch(InvalidDataException e){assert(error!=null && e.Message.Contains(error),e.Message);}
            assert(doc.GetEditSheet(),"sheet mode restored");
        }
        p.CheckEditable();
        Check();
        var c=p.fields[1].cell;
        extra.Box=new[]{(c.x+20)/1000,(c.y+1)/1000,0,(c.x+25)/1000,(c.y+3)/1000,0};
        Check("T03");
        p.fields[1].cell=null;
        Check();
        extra.Box=bottom.Box;
        Check("T03");
        extra.Box=null;
        Check("T01");
        extra.Text="";
        bottom.Text="002";
        Check("显示与模型属性不符");
        bottom.Text="001";
        bottom.PropertyLinkedText="broken";
        Check("匹配 0");
        bottom.PropertyLinkedText=top.PropertyLinkedText;
        view.Next=new IView{ReferencedDocument=part};
        Check();
        view.Next.ReferencedConfiguration="B";
        Check("T04");
        view.Next=new IView{ReferencedDocument=new Part()};
        Check("T04");
        view.Next=new IView();
        Check("T04");
        doc.Sheet.Next=null;
        Check("T04");
        doc.Sheet.Notes=new[]{top};
        top.Name=bottom.TagName;
        top.PropertyLinkedText="original";
        Check("T02",true);
        assert(top.PropertyLinkedText=="original","no partial writes");
    }
}
