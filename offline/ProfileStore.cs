using System;
using SWOffline.Layout;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;

namespace SWOffline.Profiles {
    [DataContract]
    internal sealed class DrawingProfile {
        [DataMember] public string name,drawing,format;
        [DataMember] public double widthMm,heightMm,scaleNumerator,scaleDenominator,textHeightMm,clearanceMm;
        [DataMember] public int decimals;
        [DataMember] public double frameMm;
        [DataMember] public List<ReservedArea> reserved;
        [DataMember(EmitDefaultValue=false)] public string formatSha256;
        internal static string FormatDigest(string path){
            try{
                using(var file=File.OpenRead(path))
                using(var hash=SHA256.Create()){
                    if(file.Length==0)throw new InvalidDataException("图纸格式文件为空。");
                    return BitConverter.ToString(hash.ComputeHash(file)).Replace("-","");
                }
            }catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException){
                throw new InvalidDataException("无法读取图纸格式，请检查权限或文件占用。",ex);
            }
        }
        internal void CheckFormat(string path){
            if(formatSha256!=null && !string.Equals(formatSha256,FormatDigest(path),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("图纸格式与锁定版本不符，请恢复原文件或在模板配置中核对后重新锁定。");
        }
        SheetZones ConfiguredZones()=>new SheetZones(widthMm,heightMm,frameMm,reserved,fourCorners);
        internal SheetZones Zones(){
            if(formatSha256!=null)CheckFormat(Resolve(format,true));
            return ConfiguredZones();
        }
        [DataMember] public bool isoHiddenLines,applyIsoToExisting,autoScale;
        [DataMember(EmitDefaultValue=false)] public bool fourCorners;
        [DataMember] public string font;
        [DataMember] public List<Mapping> fields;
        [OnDeserializing] void Defaults(StreamingContext context){
            reserved=new List<ReservedArea>();
            isoHiddenLines=true;applyIsoToExisting=false;
            scaleNumerator=1;scaleDenominator=2;textHeightMm=3.5;clearanceMm=.75;
            font="";decimals=2;fields=new List<Mapping>();
        }
        public DrawingProfile Copy(string newName){
            var copy=(DrawingProfile)MemberwiseClone();
            copy.name=newName;
            copy.reserved=reserved.Select(r=>r.Copy()).ToList();
            copy.fields=fields.Select(f=>new Mapping{numberPosition=f.numberPosition,target=f.target,property=f.property,cell=f.cell?.Copy()}).ToList();
            return copy;
        }
        public static string Resolve(string value,bool sheet){
            string ext=sheet?".slddrt":".drwdot";
            if(String.IsNullOrWhiteSpace(value)||!String.Equals(Path.GetExtension(value),ext,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请选择 "+ext+" 文件");
            var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"SOLIDWORKS","SOLIDWORKS 2021");
            IEnumerable<string> candidates;
            if(value==Path.GetFileName(value) && !value.Contains(":")){
                var dirs=sheet?new[]{@"lang\chinese-simplified\sheetformat",@"lang\english\sheetformat"}:new[]{"templates"};
                candidates=dirs.Select(d=>Path.Combine(root,d,value));
            } else {
                if(value.Length<4 || !Char.IsLetter(value[0]) || value[1]!=':' || (value[2]!='\\' && value[2]!='/') || value.IndexOf(':',2)>=0)
                    throw new InvalidDataException("请使用本地绝对路径或标准文件名");
                var path=Path.GetFullPath(value);
                if(new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)
                    throw new InvalidDataException("仅支持本地固定磁盘");
                candidates=new[]{path};
            }
            return candidates.FirstOrDefault(File.Exists)??throw new InvalidDataException("找不到 "+ext+" 文件");
        }
        public void CheckEditable(){
            if(!(widthMm>=1 && widthMm<=10000 && heightMm>=1 && heightMm<=10000) ||
               !(scaleNumerator>=.01 && scaleNumerator<=1000 && scaleDenominator>=.01 && scaleDenominator<=1000) ||
               !(textHeightMm>=.1 && textHeightMm<=100) ||
               !(clearanceMm>=0 && clearanceMm<=100) || decimals<0 || decimals>8)
                throw new InvalidDataException("请检查纸幅、比例、字高、净距和精度");
            // Keep the editor accessible when the pinned file is missing or replaced.
            ConfiguredZones();
            var targets=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(fields==null||fields.Any(f=>f==null||String.IsNullOrWhiteSpace(f.target)||String.IsNullOrWhiteSpace(f.property)||
                f.target.Any(char.IsControl)||f.property.Any(char.IsControl)||f.property.Contains("\"")||
                !targets.Add(f.target.Trim())))throw new InvalidDataException("标题栏字段和属性不能为空或包含控制符，属性名不能含英文双引号，字段名不能重复");
            for(int i=0;i<fields.Count;i++){
                var m=fields[i];
                try{m.cell?.Validate(widthMm,heightMm,m.target);}
                catch(InvalidDataException ex){ex.Data["titleRow"]=i;throw;}
            }
            CornerProfile.Check(this);
        }
        public void Validate(){
            CheckEditable();
            Resolve(drawing,false);CheckFormat(Resolve(format,true));
        }
    }
    [DataContract]
    internal sealed class Mapping {
        [DataMember] public string target,property;
        [DataMember(EmitDefaultValue=false)] public string numberPosition;
        [DataMember(EmitDefaultValue=false)] public TitleCell cell;
    }
    [DataContract]
    internal sealed class ProfileSet {
        [DataMember] public int schemaVersion;
        [DataMember(Name="default")] public string Default;
        [DataMember] public List<DrawingProfile> profiles=new List<DrawingProfile>();
        internal void CheckNames(){
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(profiles==null||profiles.Any(p=>p==null||String.IsNullOrWhiteSpace(p.name)||p.name!=p.name.Trim()||!names.Add(p.name))
                ||!profiles.Any(p=>p.name==Default))throw new InvalidDataException("配置名称须唯一且必须选定默认模板");
        }
        public void Validate(){
            CheckNames();
            foreach(var p in profiles){
                try{p.Validate();}
                catch(InvalidDataException ex){ex.Data["profile"]=p.name;throw;}
            }
        }
    }
    internal sealed class ProfileStore {
        const int Current=1;
        readonly string path;
        byte[] previous,backup;
        ProfileSet editable;
        bool upgrade;
        internal bool UpgradePending=>upgrade;
        internal bool UsingSeed=>editable!=null && previous==null && backup==null;
        internal bool Restoring=>backup!=null;
        readonly DataContractJsonSerializer codec=new DataContractJsonSerializer(typeof(ProfileSet));
        public ProfileStore(string file){path=file;}

        // DataContractJsonSerializer silently drops unknown members. Inspect the
        // JSON envelope and nested keys before exposing anything to the editor.
        static readonly Dictionary<Type,Dictionary<string,System.Reflection.FieldInfo>> members=
            new[]{typeof(ProfileSet),typeof(DrawingProfile),typeof(Mapping),typeof(TitleCell),typeof(ReservedArea)}
            .ToDictionary(t=>t,t=>t.GetFields().Where(f=>Attribute.IsDefined(f,typeof(DataMemberAttribute)))
                .ToDictionary(f=>((DataMemberAttribute)Attribute.GetCustomAttribute(f,typeof(DataMemberAttribute))).Name??f.Name));
        static void CheckKeys(System.Xml.XmlElement node,Type type,bool versioned){
            if(node.GetAttribute("type")!="object")throw new InvalidDataException("模板对象格式不正确。");
            var keys=new HashSet<string>(StringComparer.Ordinal);
            foreach(System.Xml.XmlElement child in node.ChildNodes){
                string key=child.LocalName;
                if(!members[type].TryGetValue(key,out var field) || !keys.Add(key) || child.NamespaceURI!=""){
                    var error=new InvalidDataException("模板配置含未知或重复字段，请使用对应版本打开。");
                    error.Data["unsupported"]=true;
                    throw error;
                }
                if(type==typeof(ProfileSet) && key=="schemaVersion" &&
                    (child.GetAttribute("type")!="number" || child.InnerText!=Current.ToString(System.Globalization.CultureInfo.InvariantCulture))){
                    var error=new InvalidDataException("模板配置版本不受支持，请使用对应版本打开。");
                    error.Data["unsupported"]=true;
                    throw error;
                }
                var t=field.FieldType;
                if(t.IsGenericType && t.GetGenericTypeDefinition()==typeof(List<>)){
                    if(child.GetAttribute("type")!="array")throw new InvalidDataException("模板列表字段格式不正确。");
                    foreach(System.Xml.XmlElement item in child.ChildNodes)CheckKeys(item,t.GetGenericArguments()[0],versioned);
                }else if(t==typeof(TitleCell)){
                    if(child.GetAttribute("type")!="null")CheckKeys(child,t,versioned);
                }else{
                    string kind=child.GetAttribute("type");
                    string expected=t==typeof(string)?"string":t==typeof(bool)?"boolean":"number";
                    if(kind!=expected && !(kind=="null" && t==typeof(string)))
                        throw new InvalidDataException("模板字段类型不正确。");
                }
            }
            if(versioned && members[type].Any(kv=>!keys.Contains(kv.Key) &&
                ((DataMemberAttribute)Attribute.GetCustomAttribute(kv.Value,typeof(DataMemberAttribute))).EmitDefaultValue))
                throw new InvalidDataException("版本化配置缺少字段，请检查配置文件。");
        }
        ProfileSet Decode(byte[] bytes){
            try{
                var tree=new System.Xml.XmlDocument{XmlResolver=null};
                using(var reader=JsonReaderWriterFactory.CreateJsonReader(bytes,new System.Xml.XmlDictionaryReaderQuotas()))
                    tree.Load(reader);
                CheckKeys(tree.DocumentElement,typeof(ProfileSet),tree.DocumentElement["schemaVersion"]!=null);
                using(var stream=new MemoryStream(bytes)){
                    var data=(ProfileSet)codec.ReadObject(stream);
                    data.CheckNames();
                    foreach(var p in data.profiles)p.CheckEditable();
                    return data;
                }
            }catch(Exception e) when(e is SerializationException || e is System.Xml.XmlException ||
                e is FormatException || e is OverflowException){
                throw new InvalidDataException("无法解析个人模板配置，原文件已保留。",e);
            }
        }
        public ProfileSet Load(string seed){
            editable=null;backup=null;upgrade=false;
            previous=File.Exists(path)?File.ReadAllBytes(path):null;
            if(previous==null && File.Exists(path+".bak"))
                throw new InvalidDataException("个人模板配置缺失，检测到备份，请在模板配置中复核。");
            var data=Decode(previous??File.ReadAllBytes(seed));
            upgrade=previous!=null && data.schemaVersion==0;
            return editable=data;
        }

        // Only the configuration dialog may offer recovery. Drawing commands
        // must never quietly switch to stale templates or the factory defaults.
        public ProfileSet LoadForEditor(string seed,Func<bool> confirm){
            try{return Load(seed);}
            catch(InvalidDataException ex) when(!ex.Data.Contains("unsupported") && File.Exists(path+".bak")){
                var bytes=File.ReadAllBytes(path+".bak");
                var data=Decode(bytes);
                if(!confirm())return null;
                backup=bytes;
                return editable=data;
            }
        }
        void PreserveLegacy(){
            string hash;
            using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(previous)).Replace("-","");
            string archive=path+".legacy-"+hash;
            if(!File.Exists(archive)){
                string tmp=archive+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write)){
                        file.Write(previous,0,previous.Length);
                        file.Flush(true);
                    }
                    File.Move(tmp,archive);
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
            if(!File.ReadAllBytes(archive).SequenceEqual(previous))
                throw new InvalidDataException("旧版模板快照不一致，未保存。");
        }
        public void Save(ProfileSet data){
            if(data==null || !ReferenceEquals(data,editable))
                throw new InvalidDataException("请重新打开模板配置后再保存。");
            data.Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            using(var guard=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){
                if((previous==null?File.Exists(path):!File.Exists(path)||!File.ReadAllBytes(path).SequenceEqual(previous)) ||
                    (backup!=null && !File.ReadAllBytes(path+".bak").SequenceEqual(backup)))
                    throw new InvalidDataException("配置或备份已在其他窗口变更，请重新打开");
                try{
                    var nextSet=new ProfileSet{schemaVersion=Current,Default=data.Default,profiles=data.profiles};
                    using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write)){
                        codec.WriteObject(output,nextSet);output.Flush(true);
                    }
                    var next=File.ReadAllBytes(tmp);
                    Decode(next).Validate();
                    if(upgrade)PreserveLegacy();
                    if(previous==null)File.Move(tmp,path);
                    else File.Replace(tmp,path,backup==null?path+".bak":path+".rejected-"+Guid.NewGuid().ToString("N"));
                    data.schemaVersion=Current;
                    previous=next;backup=null;upgrade=false;
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
        }
    }
}
