using System;
using System.IO;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Profiles {
    internal static class DimensionStyle {
        const int FontId=(int)swUserPreferenceTextFormat_e.swDetailingDimensionTextFormat;
        const int PrecisionId=(int)swUserPreferenceIntegerValue_e.swDetailingLinearDimPrecision;
        static readonly swUserPreferenceOption_e[] Types={
            swUserPreferenceOption_e.swDetailingDimension,
            swUserPreferenceOption_e.swDetailingLinearDimension,
            swUserPreferenceOption_e.swDetailingOrdinateDimension,
            swUserPreferenceOption_e.swDetailingHoleDimension,
            swUserPreferenceOption_e.swDetailingDiameterDimension,
            swUserPreferenceOption_e.swDetailingRadiusDimension
        };

        internal const string PdfWarning="P04 微软雅黑可能导致 PDF 孔注缺字。请明确选择已验证字体（如宋体）并重新复核。";
        internal static bool UnsafePdfFace(string face){
            if(string.IsNullOrWhiteSpace(face))return false;
            var name=face.Trim().TrimStart('@').Replace(" ","");
            return name.Equals("微软雅黑",StringComparison.OrdinalIgnoreCase) ||
                name.Equals("MicrosoftYaHei",StringComparison.OrdinalIgnoreCase);
        }
        internal static bool UnsafePdfDocument(IModelDoc2 doc){
            foreach(var kind in Types){
                var f=doc.Extension.GetUserPreferenceTextFormat(FontId,(int)kind);
                if(f==null)throw new InvalidDataException("P05 无法核对图纸尺寸字体。");
                if(UnsafePdfFace(f.TypeFaceName))return true;
            }
            return false;
        }
        internal static bool UnsafePdfAnnotation(IAnnotation ann){
            int count=ann.GetTextFormatCount();
            for(int i=0;i<count;i++){
                var f=ann.GetTextFormat(i) as ITextFormat;
                if(f==null)throw new InvalidDataException("P05 无法核对标注字体。");
                if(UnsafePdfFace(f.TypeFaceName))return true;
            }
            return false;
        }
        // Only the document extension of a freshly created drawing is writable here.
        internal static void Apply(IModelDoc2 doc,DrawingProfile p){
            if(!(doc is IDrawingDoc) || doc.GetPathName()!="")
                throw new InvalidDataException("标注样式仅适用于新建工程图。");
            foreach(var kind in Types)Set(doc.Extension,p,(int)kind);
            Verify(doc,p.textHeightMm,p.decimals,p.font);
        }
        static void Set(IModelDocExtension ext,DrawingProfile p,int scope){
            var f=ext.GetUserPreferenceTextFormat(FontId,scope);
            if(f==null)throw new InvalidDataException("无法读取图纸尺寸字体。"+(swUserPreferenceOption_e)scope);
            if(!string.IsNullOrWhiteSpace(p.font)){
                using(var family=new System.Drawing.FontFamily(p.font.Trim()))
                    f.TypeFaceName=p.font.Trim();
            }
            f.CharHeight=p.textHeightMm*.001;
            if(!ext.SetUserPreferenceTextFormat(FontId,scope,f))
                throw new InvalidDataException("无法写入尺寸字体和字高。"+(swUserPreferenceOption_e)scope);
            if(!ext.SetUserPreferenceInteger(PrecisionId,scope,p.decimals))
                throw new InvalidDataException("无法写入线性尺寸精度。"+(swUserPreferenceOption_e)scope);
        }
        internal static void Verify(IModelDoc2 doc,double mm,int places,string face){
            foreach(var kind in Types)Read(doc.Extension,mm,places,face,(int)kind);
        }
        static void Read(IModelDocExtension ext,double mm,int places,string face,int scope){
            var f=ext.GetUserPreferenceTextFormat(FontId,scope);
            if(f==null || !(Math.Abs(f.CharHeight*1000-mm)<.001) ||
               (!string.IsNullOrWhiteSpace(face) && !string.Equals(f.TypeFaceName,face.Trim(),StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("尺寸字体或字高与配置不符。"+(swUserPreferenceOption_e)scope);
            if(ext.GetUserPreferenceInteger(PrecisionId,scope)!=places)
                throw new InvalidDataException("线性尺寸精度与配置不符。"+(swUserPreferenceOption_e)scope);
        }
    }
}
