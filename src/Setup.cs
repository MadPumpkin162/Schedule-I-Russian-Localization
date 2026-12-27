using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using Microsoft.Win32;
using System.Threading;
class Setup : Build {
 static string P(params string[] p) {return Path.Combine(p);}
 const string Game="Schedule I", Data=Game+"_Data", Exe=Game+".exe";
 static string App=AppDomain.CurrentDomain.BaseDirectory;
 static void Check(bool ok,string error) {if(!ok)throw new InvalidOperationException(error);}
 static string Sha(byte[] b) {using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","");}
 static string FileSha(string path) {
  Regular(path);
  using(var f=File.OpenRead(path))using(var h=SHA256.Create())
   return BitConverter.ToString(h.ComputeHash(f)).Replace("-","");
 }
 static void Regular(string p) {
  Check(File.Exists(p),"Файл не найден: "+p);
  Check((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"Файл является ссылкой: "+p);
 }
 static byte[] Read(string p){Regular(p);return File.ReadAllBytes(p);}
 static void Folders(string p){
  for(var d=new DirectoryInfo(p);d!=null;d=d.Parent)
   if(d.Exists)Check((d.Attributes&FileAttributes.ReparsePoint)==0,"Папка является ссылкой: "+d.FullName);
 }
 static void CheckGame() {
  Check(Process.GetProcessesByName(Game).Length==0,"Закройте игру Schedule I и повторите попытку.");
 }
 static string Field(string text,string key) {
  return Regex.Match(text,"\""+key+"\"\\s+\"([^\"]+)\"",RegexOptions.IgnoreCase).Groups[1].Value.Replace(@"\\",@"\");
 }
 static string Manifest(string apps) {return P(apps,"appmanifest_3164500.acf");}
 static string Version(string root){
  var parent=Directory.GetParent(root);
  if(parent==null||parent.Parent==null||!parent.Name.Equals("common",StringComparison.OrdinalIgnoreCase))return "";
  var acf=Manifest(parent.Parent.FullName);
  if(!File.Exists(acf))return "";
  var s=File.ReadAllText(acf);
  Check(Field(s,"appid")=="3164500" && Field(s,"buildid")=="27661134","Сборка Steam изменилась. Нужен Build 27661134. Файлы другой версии не заменяются.");
  string flags=Field(s,"StateFlags");
  Check(flags==""||flags=="4"||flags=="6","Дождитесь окончания обновления или проверки файлов в Steam.");
  return Field(s,"TargetBuildID");
 }
 static List<string> Find(){
  var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  foreach(var k in new[]{@"HKEY_CURRENT_USER\Software\Valve\Steam",@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam",@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam"}){
   try {var s=Registry.GetValue(k,k.StartsWith("HKEY_CURRENT")?"SteamPath":"InstallPath",null) as string;
    if(!String.IsNullOrEmpty(s))roots.Add(Path.GetFullPath(s));}catch(Exception){}
  }
  roots.Add(P(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam"));
  foreach(var drive in DriveInfo.GetDrives()){
   if(drive.DriveType==DriveType.Fixed||drive.DriveType==DriveType.Removable){
    foreach(var name in new[]{"Steam","SteamLibrary",@"Program Files (x86)\Steam",@"Program Files\Steam"})
     roots.Add(P(drive.Name,name));
   }
  }
  foreach(var r in roots.ToArray())foreach(var folder in new[]{"steamapps","config"})try {
   string vdf=P(r,folder,"libraryfolders.vdf");
   if(File.Exists(vdf))foreach(Match m in Regex.Matches(File.ReadAllText(vdf),"(?im)^\\s*\"(?:path|[0-9]+)\"\\s+\"([^\"]+)\"")){
    var v=m.Groups[1].Value.Replace(@"\\",@"\");
    if(Regex.IsMatch(v,@"^[A-Za-z]:[\\/]"))roots.Add(Path.GetFullPath(v));
   }
  }catch(Exception){}
  foreach(var r in roots)try {
   var apps=P(r,"steamapps");string dir=Game;
   if(File.Exists(Manifest(apps)))dir=Field(File.ReadAllText(Manifest(apps)),"installdir");
   if(String.IsNullOrEmpty(dir)||Path.GetFileName(dir)!=dir)continue;
   var g=P(apps,"common",dir);
   if(File.Exists(P(g,Exe))&&Directory.Exists(P(g,Data)))found.Add(g);
  }catch(Exception){}
  return found.OrderBy(x=>x).ToList();
 }
 static string Choose(){
  var found=Find();
  for(int i=0;i<found.Count;i++)Console.WriteLine("  {0}. {1}",i+1,found[i]);
  Console.WriteLine("Введите номер из списка или полный путь к папке с Schedule I.exe.");
  Console.WriteLine("Можно перетащить папку в это окно. Пустая строка — отмена.");
  var s=(Console.ReadLine()??"").Trim().Trim('"');int n;
  if(int.TryParse(s,out n)&&n>=1&&n<=found.Count)return found[n-1];
  return s;
 }
 static int BE(byte[] b,int o) {
  return (b[o]<<24)|(b[o+1]<<16)|(b[o+2]<<8)|b[o+3];
 }
 static int Len(byte[] b,ref int i,int n){
  if(n==15){int t;do{t=b[i++];n+=t;}while(t==255);}return n;
 }
 static void Decode(byte[] b,int i,int size,byte[] output,ref int w){
  int end=i+size;
  while(i<end){
   int flags=b[i++],n=Len(b,ref i,flags>>4);
   Buffer.BlockCopy(b,i,output,w,n);i+=n;w+=n;
   if(i==end)break;
   int offset=b[i]+256*b[i+1];i+=2;
   Check(offset>0 && offset<=w,"Ошибка блока Unity");
   n=4+Len(b,ref i,flags&15);
   while(n-->0){output[w]=output[w-offset];w++;}
  }
  Check(i==end,"Ошибка длины блока");
 }
 static byte[] Raw(byte[] b){
  int len=BE(b,38),w=0;
  var header=new byte[BE(b,42)];
  Decode(b,64,len,header,ref w);
  int start=(64+len+15)&~15,total=0,count=BE(header,16);
  for(int j=0;j<count;j++)total+=BE(header,20+j*10);
  byte[] output=new byte[total];w=0;
  for(int j=0;j<count;j++){
   int p=20+j*10,c=BE(header,p+4),s=BE(header,p),kind=header[p+9]&63,prev=w;
   if(kind==0){Buffer.BlockCopy(b,start,output,w,c);w+=c;}
   else {Check(kind==2||kind==3,"Неверная упаковка");Decode(b,start,c,output,ref w);}
   Check(w==prev+s,"Ошибка распаковки");start+=c;
  }
  return output;
 }
 static byte[] Rebuild(int index,byte[] orig){
  var delta=Read(P(App,index+".patch"));
  Check(Sha(delta)==Deltas[index],"Повреждён патч. Распакуйте ZIP заново.");
  var input=index==2?orig:Raw(orig);
  using(var r=new BinaryReader(new MemoryStream(delta)))
  using(var dst=new MemoryStream()){
   while(r.BaseStream.Position<delta.Length){
    int pos=r.ReadInt32(),n=r.ReadInt32();
    if(pos<0)dst.Write(r.ReadBytes(n),0,n);
    else dst.Write(input,pos,n);
   }
   return dst.ToArray();
  }
 }


 static byte[] Patch(byte[] orig,bool keyboard){
  var buf=(byte[])orig.Clone();
  if(keyboard){foreach(var d in KeyBytes)buf[d.Key]=d.Value;}
  return buf;
 }
 static void Change(string path,byte[] before,byte[] after,bool create){
  var tmp=P(Path.GetDirectoryName(path),".ru-"+Guid.NewGuid().ToString("N")+".tmp");
  bool own=false;
  try {
   using(var w=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
    own=true;w.Write(after,0,after.Length);w.Flush(true);
   }
   Check(FileSha(tmp)==Sha(after),"Не удалось записать временную копию.");
   if(create)File.Move(tmp,path);
   else{
    Check(FileSha(path)==Sha(before),"Во время работы файл изменился: "+path);
    File.Replace(tmp,path,null);
   }
   own=false;
  } finally {if(own&&File.Exists(tmp))File.Delete(tmp);}
 }
 static void Run(string root,bool install){
  CheckGame();
  Regular(P(root,Exe));
  var aa=P(root,Data,"StreamingAssets","aa");
  var folder=P(aa,"StandaloneWindows64");
  var backup=P(root,"ScheduleI-RU.Backup.27661134");
  Folders(folder);Folders(backup);
  var pending=Version(root);
  if(pending!=""&&pending!="0"&&pending!="27661134")
   Console.WriteLine("Внимание! Steam указал обновление до {0}. Оно может заменить файлы игры.",pending);
  var guard=new[]{P(root,Data,"globalgamemanagers"),P(folder,"localization-assets-shared_assets_all.bundle"),P(aa,"settings.json")};
  Action compatible=delegate {
   CheckGame();Version(root);
   for(int i=0;i<guard.Length;i++)Check(FileSha(guard[i])==Guards[i],"Изменилась версия игры: "+guard[i]);
  };
  compatible();
  var dest=Names.Select(x=>P(x=="resources.assets"?P(root,Data):x=="catalog.json"?aa:folder,x)).ToArray();
  var bak=Names.Select(x=>P(backup,x)).ToArray();
  var prev=dest.Select(x=>Read(x)).ToArray();
  var orig=new byte[Names.Length][];var desired=new byte[Names.Length][];
  for(int i=0;i<Names.Length;i++){
   var h=Sha(prev[i]);
   Check(h==Old[i]||h==New[i]||h==Previous[i],"Неизвестная версия или повреждение: "+Names[i]+". Замена запрещена.");
   if(File.Exists(bak[i])){
    Check(FileSha(bak[i])==Old[i],"Повреждена резервная копия: "+bak[i]+". Она не будет перезаписана.");
    orig[i]=(h==Old[i])?prev[i]:(install && h==New[i]?null:Read(bak[i]));
   }else{
    Check(h==Old[i],"Отсутствует оригинал: "+bak[i]+". Используйте проверку файлов в Steam.");
    orig[i]=prev[i];
   }
   if(!install)desired[i]=orig[i];
   else if(h==New[i])desired[i]=prev[i];
   else desired[i]=i==3?Patch(orig[i],true):Rebuild(i,orig[i]);
   Check(Sha(desired[i])==(install?New[i]:Old[i]),"Повреждён файл русификатора: "+Names[i]+". Заново распакуйте архив.");
  }
  var todo=Enumerable.Range(0,Names.Length).Where(i=>Sha(prev[i])!=Sha(desired[i])).ToArray();
  if(todo.Length==0){
   Console.WriteLine(install?"Русификатор уже установлен. Проверка пройдена.":"Уже установлены оригинальные файлы. Изменения не нужны.");return;
  }
  if(install){
   Directory.CreateDirectory(backup);Folders(backup);
   foreach(int i in todo){
    if(!File.Exists(bak[i]))Change(bak[i],null,orig[i],true);
    Check(FileSha(bak[i])==Old[i],"Не удалось подтвердить резервную копию.");
   }
  }
  var done=new Stack<int>();
  try{
   foreach(int i in todo){
    compatible();Check(FileSha(bak[i])==Old[i],"Копия изменилась во время работы.");
    Change(dest[i],prev[i],desired[i],false);done.Push(i);
    Console.WriteLine("Обновлён файл: "+Names[i]);
   }
   compatible();
   for(int i=0;i<Names.Length;i++)Check(FileSha(dest[i])==(install?New[i]:Old[i]),"Не пройдена итоговая проверка: "+dest[i]);
  } catch(Exception err){
   bool ok=true;
   foreach(int i in done)try{
    compatible();Change(dest[i],desired[i],prev[i],false);
    Check(FileSha(dest[i])==Sha(prev[i]),"Ошибка проверки отката.");
   }catch(Exception e){ok=false;Console.Error.WriteLine(e.Message);}
   throw new IOException(err.Message+Environment.NewLine+(ok?"Изменения отменены.":"Откат не завершён. Закройте игру, проверьте версию и запустите удаление. Копии: "+backup));
  }
  Console.WriteLine(install?"Установка завершена. Выберите в игре English.":"Оригинальные файлы восстановлены. Проверка SHA-256 пройдена.");
  Console.WriteLine("Резервные копии: "+backup);
 }
 static int Main(string[] args){
  try{
   Console.OutputEncoding=new UTF8Encoding(false);
   Console.WriteLine("Schedule I  |  Русский язык  |  0.4.9f5  |  27661134  |  MadPumpkin · Предварительная версия 0.2");
   Console.WriteLine("Русификатор абсолютно бесплатен. Можно дорабатывать и делиться бесплатно.");
   Console.WriteLine("Продажа и заработок на основе проекта запрещены. Условия в LICENSE.txt.");
   Console.WriteLine("https://github.com/MadPumpkin162/Schedule-I-Russian-Localization");
   Console.WriteLine("Ошибки и сбои — dmjon162@gmail.com. Исправляю по мере возможности.");
   Console.WriteLine("Идёт вычитка машинного перевода. Инструкция и кнопка для письма в файле Инструкция.html.");
   Check(args.Length>=1&&(args[0]=="install"||args[0]=="uninstall"),"Запустите Install.bat или Uninstall.bat.");
   var install=args[0]=="install";
   Console.WriteLine(install?"Установка":"Восстановление английской версии");
   string path=args.Length>1?args[1]:Choose();
   if(String.IsNullOrWhiteSpace(path)){Console.WriteLine("Отменено.");return 2;}
   Check(Path.IsPathRooted(path)&&path.Length>=3&&path[1]==':',"Укажите полный путь на локальном диске.");
   path=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
   Check(path.Length>3 && path[2]==Path.DirectorySeparatorChar,"Выберите папку игры.");
   if(args.Length==1){
    Console.WriteLine(path);
    Console.WriteLine("Будут проверены два пакета локализации, catalog.json и resources.assets (подписи клавиш).");
    Console.WriteLine("Закройте игру и дождитесь окончания загрузок Steam. Для установки оставьте 600 МБ свободного места.");
    Console.WriteLine("Для продолжения введите 1 и нажмите Enter. Любой другой ответ — отмена.");
    if(Console.ReadLine()!="1")return 2;
   }
   bool owner;
   using(var gate=new Mutex(true,@"Local\ScheduleI_RU_Setup_3164500",out owner)){
    Check(owner,"Другая копия установщика уже запущена.");
    Run(path,install);
   }
   return 0;
  }catch(Exception e){Console.Error.WriteLine("Ошибка: "+e.Message);return 1;}
  finally {if(args.Length==1) Console.WriteLine("Нажмите любую клавишу, чтобы закрыть окно.");}
 }
}
