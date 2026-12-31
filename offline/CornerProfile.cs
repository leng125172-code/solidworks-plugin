using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SWOffline.Layout;

namespace SWOffline.Profiles {
    internal static class CornerProfile {
        internal const string NumberSpec="图号/规格";
        // Suggestions only. Loading a profile never adds or renames a mapping.
        internal static string[] PropertyChoices()=>new[]{NumberSpec,"名称","材料","设计者","日期","数量",
            "项目","零件等级","固定资产编号","ERP代码","Description"};
        static readonly string[] names={"右上偏差与粗糙度","左下技术要求","左上倒置图号","底部标题栏"};
        internal static int Role(ReservedArea area)=>Array.IndexOf(names,area.name.Trim());

        // Starting dimensions for a new profile only. Actual limits come from the local format.
        internal static DrawingProfile Create(DrawingProfile source,string name){
            source.CheckEditable();
            if(source.fourCorners) return source.Copy(name);
            var p=source.Copy(name);
            double m=p.frameMm,w=p.widthMm-2*m,h=p.heightMm-2*m;
            if(w<180 || h<180)throw new InvalidDataException("四角示例需要至少 180 × 180 mm 的图框内空间。");
            ReservedArea Box(int i,double x,double y,double a,double b)=>
                new ReservedArea{name=names[i],x=x,y=y,width=a,height=b};
            var regions=new List<ReservedArea>{
                Box(0,p.widthMm-m-85,p.heightMm-m-40,85,40),
                Box(1,m,m+56,Math.Min(155,w),36),
                Box(2,m,p.heightMm-m-14,85,14),
                Box(3,m,m,w,56)
            };
            foreach(var r in p.reserved){
                if(r.name.Trim()=="标题栏" && r.x>=m && r.y>=m && r.x+r.width<=m+w && r.y+r.height<=m+56)continue;
                regions.Add(r);
            }
            p.reserved=regions;
            var bottom=p.fields.SingleOrDefault(f=>f.target.Trim()=="图号");
            if(bottom==null)bottom=new Mapping{target="图号",property="图号"};
            p.fields.Remove(bottom);
            bottom.numberPosition="底部";
            p.fields.Insert(0,bottom);
            p.fields.Insert(0,new Mapping{target="倒置图号",property=bottom.property,numberPosition="左上"});
            p.fourCorners=true;
            p.CheckEditable();
            return p;
        }

        static Mapping[] NumberFields(DrawingProfile p){
            if(!p.fourCorners || p.fields.Count(f=>!string.IsNullOrWhiteSpace(f.numberPosition))!=2 ||
                p.fields.Count(f=>f.numberPosition=="左上")!=1 || p.fields.Count(f=>f.numberPosition=="底部")!=1)
                throw new InvalidDataException("四角模板的图号位置须各有一个左上、底部，其余留空。");
            return new[]{p.fields.Single(f=>f.numberPosition=="左上"),p.fields.Single(f=>f.numberPosition=="底部")};
        }

        internal static int[] UseNumberSpec(DrawingProfile p){
            var pair=NumberFields(p);
            foreach(var field in pair)field.property=NumberSpec;
            return pair.Select(f=>p.fields.IndexOf(f)).ToArray();
        }

        internal static void Check(DrawingProfile p){
            if(!p.fourCorners && p.fields.All(f=>string.IsNullOrWhiteSpace(f.numberPosition)))return;
            var pair=NumberFields(p);
            if(pair[0].property.Trim()!=pair[1].property.Trim())
                throw new InvalidDataException("左上和底部图号必须使用同一个零件属性。");
            var regions=names.Select(n=>p.reserved.SingleOrDefault(r=>r.name.Trim()==n)).ToArray();
            for(int i=0;i<regions.Length;i++){
                var a=regions[i];
                if(a==null)throw new InvalidDataException("四角模板缺少禁放区 "+names[i]);
                if(regions.Take(i).Any(b=>a.x<b.x+b.width && b.x<a.x+a.width && a.y<b.y+b.height && b.y<a.y+a.height))
                    throw new InvalidDataException("四角禁放区重叠，请检查 "+names[i]);
            }
            for(int i=0;i<p.fields.Count;i++){
                var f=p.fields[i];
                var a=f.cell;
                if(a==null)continue;
                foreach(var other in p.fields.Take(i)){
                    var b=other.cell;
                    if(b==null)continue;
                    // Shared borders are allowed, including decimal millimetre roundoff.
                    if(a.Overlaps(b)){
                        var error=new InvalidDataException("标题栏文字区重叠，请检查 "+other.target+" 和 "+f.target);
                        error.Data["titleRow"]=i;
                        throw error;
                    }
                }
                var area=Area(p,f);
                if(!area.Contains(a.x,a.y,a.x+a.width,a.y+a.height))
                    throw new InvalidDataException("文字区超出指定图号区或标题栏，请检查 "+f.target);
            }
        }

        internal static TitleCell Area(DrawingProfile p,Mapping f){
            var a=p.reserved.Single(r=>r.name.Trim()==names[f.numberPosition=="左上"?2:3]);
            return new TitleCell{x=a.x,y=a.y,width=a.width,height=a.height};
        }
        internal static bool CorrectAngle(string position,double radians)=>
            string.IsNullOrWhiteSpace(position) || Math.Abs(Math.IEEERemainder(radians-(position=="左上"?Math.PI:0),2*Math.PI))<1e-5;
    }
}
