#if !TEST
using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

internal sealed class LoginWindow : Form {
    static readonly Color Ink=Color.FromArgb(22,30,44),PanelColor=Color.FromArgb(36,48,67),
        Gold=Color.FromArgb(241,204,136),Light=Color.FromArgb(233,240,250),Muted=Color.FromArgb(183,200,219);
    readonly LoginBook book;
    readonly LoginTarget target;
    readonly string root,source;
    readonly TextBox query=new TextBox();
    readonly ListView list=new ListView();
    readonly CheckBox rememberOpen=new CheckBox();
    readonly Label status=new Label(),position=new Label(),count=new Label();
    readonly Button launch,learn,prepare,cancel,edit,remove,add;
    readonly Timer timer=new Timer{Interval=250};
    readonly Stopwatch clock=new Stopwatch();
    LoginSequence seq;
    LoginBook.Entry pending;
    bool opening;
    int keyId;
    string currentInstruction;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);

    internal static void Open(IWin32Window owner,string folder,string program,bool automatic){
        try{
            if(String.IsNullOrWhiteSpace(folder)||!Path.IsPathRooted(folder))throw new DirectoryNotFoundException();
            string root=Path.GetFullPath(folder).TrimEnd('\\');
            Installer.CheckTree(root);
            if(!File.Exists(Path.Combine(root,".octo-forever")) || !File.Exists(Path.Combine(root,"_forever_","Wow.exe")))
                throw new DirectoryNotFoundException();
            var local=LoginBook.ForRoot(root);
            if(automatic && !local.ShowWithPlay)return;
            using(var dlg=new LoginWindow(root,program,local))dlg.ShowDialog(owner);
        }catch(DirectoryNotFoundException){
            if(!automatic)MessageBox.Show(owner,"请先选择包含 _forever_ 的本机游戏目录。","登录助手");
        }catch(Exception){
            if(!automatic)MessageBox.Show(owner,"本机登录资料暂时无法读取，原文件已保留。可从官方启动器手动登录。","登录助手");
        }
    }
    static Button MakeButton(string text,int width,bool primary=false){
        var b=new Button{Text=text,Width=width,Height=34,FlatStyle=FlatStyle.Flat,AutoEllipsis=true,
            BackColor=primary?Gold:PanelColor,ForeColor=primary?Ink:Light,Cursor=Cursors.Hand,Margin=new Padding(0,2,8,2)};
        b.FlatAppearance.BorderSize=0;return b;
    }
    static FlowLayoutPanel Line(){
        return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty};
    }
    static void Place(TableLayoutPanel p,Control c,int h){
        int row=p.RowCount++;p.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
        p.Controls.Add(c,0,row);
    }
    internal LoginWindow(string game,string program,LoginBook data){
        root=game;source=program;book=data;target=new LoginTarget(game);
        Font=new Font("Microsoft YaHei UI",10);ForeColor=Light;BackColor=Ink;
        Text="OctoCN    /    Forever 登录助手";StartPosition=FormStartPosition.CenterScreen;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(766,562);MinimumSize=new Size(704,505);KeyPreview=true;AutoScroll=true;
        var body=new TableLayoutPanel{ColumnCount=1,RowCount=0,Padding=new Padding(20,16,20,12),Dock=DockStyle.Fill};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Controls.Add(body);
        var title=Line();
        title.Controls.Add(new Label{Text="登录助手",Font=new Font(Font.FontFamily,16,FontStyle.Bold),
            ForeColor=Gold,Size=new Size(128,38),TextAlign=ContentAlignment.MiddleLeft});
        launch=MakeButton("启动无限",155,true);
        rememberOpen.Text="随「启动无限」显示助手";rememberOpen.Checked=book.ShowWithPlay;
        rememberOpen.AutoSize=true;rememberOpen.Margin=new Padding(12,8,0,0);
        title.Controls.Add(launch);title.Controls.Add(rememberOpen);Place(body,title,44);
        Place(body,new Label{Text=root,UseMnemonic=false,AutoEllipsis=true,ForeColor=Muted,Dock=DockStyle.Fill},28);
        var find=Line();query.Width=270;query.MaxLength=128;query.AccessibleName="按账号或备注搜索";
        find.Controls.Add(new Label{Text="搜索   Ctrl+F",Width=115,Height=30,TextAlign=ContentAlignment.MiddleLeft});
        find.Controls.Add(query);count.Width=190;count.Height=30;count.ForeColor=Muted;
        count.TextAlign=ContentAlignment.MiddleLeft;find.Controls.Add(count);Place(body,find,38);
        list.Dock=DockStyle.Fill;list.View=View.Details;list.HeaderStyle=ColumnHeaderStyle.Nonclickable;
        list.FullRowSelect=true;list.MultiSelect=false;list.HideSelection=false;list.BackColor=PanelColor;
        list.BorderStyle=BorderStyle.None;list.ForeColor=Light;list.AccessibleName="本机账号";
        list.Columns.Add("账号",235);list.Columns.Add("备注",260);list.Columns.Add("密码",118);
        list.Resize+=(s,e)=>{int width=Math.Max(450,list.ClientSize.Width-24);
            list.Columns[0].Width=width*39/100;list.Columns[1].Width=width*40/100;list.Columns[2].Width=width*21/100;};
        Place(body,list,0);
        var tools=Line();
        add=MakeButton("新增账号",106);edit=MakeButton("编辑",78);remove=MakeButton("删除",78);
        learn=MakeButton("校准输入框",126);position.Width=185;position.Height=32;
        position.TextAlign=ContentAlignment.MiddleLeft;position.ForeColor=Muted;
        tools.Controls.AddRange(new Control[]{add,edit,remove,learn,position});Place(body,tools,44);
        var actions=Line();prepare=MakeButton("准备填写",126,true);cancel=MakeButton("取消本次",112);
        actions.Controls.AddRange(new Control[]{prepare,cancel,new Label{Text="F8 账号    /    F9 密码    /    手动提交",Width=360,
            Height=33,ForeColor=Gold,TextAlign=ContentAlignment.MiddleLeft}});
        Place(body,actions,43);
        status.Dock=DockStyle.Fill;status.Padding=new Padding(10,8,10,4);status.BackColor=PanelColor;
        status.ForeColor=Light;status.UseMnemonic=false;Place(body,status,81);
        Place(body,new Label{Text="仅在本机使用。校准不能辨认输入框内容，界面变动后请重新校准。",ForeColor=Muted,
            Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},30);
        launch.Click+=async(s,e)=>await LaunchForever();
        add.Click+=(s,e)=>Edit(null);edit.Click+=(s,e)=>{if(Selected!=null)Edit(Selected);};
        remove.Click+=(s,e)=>Delete();learn.Click+=(s,e)=>Begin(true);
        prepare.Click+=(s,e)=>Begin(false);cancel.Click+=(s,e)=>Stop("操作已取消。");
        rememberOpen.Click+=(s,e)=>{
            try{book.SetShow(rememberOpen.Checked);}
            catch(Exception){rememberOpen.Checked=book.ShowWithPlay;status.Text="无法保存偏好。请关闭重复打开的助手后重试。";}
        };
        query.TextChanged+=(s,e)=>RefreshList(null);
        list.SelectedIndexChanged+=(s,e)=>EnableActions();
        list.DoubleClick+=(s,e)=>{if(prepare.Enabled)Begin(false);};
        KeyDown+=(s,e)=>{
            if(e.Control && e.KeyCode==Keys.F && query.Enabled){query.Focus();query.SelectAll();e.SuppressKeyPress=true;}
            if(e.KeyCode==Keys.Escape && seq!=null){Stop("操作已取消。");e.SuppressKeyPress=true;}
        };
        timer.Tick+=(s,e)=>{if(clock.ElapsedMilliseconds>=45000)Stop("确认已过期。没有自动提交。");else Countdown();};
        FormClosing+=(s,e)=>{if(opening){e.Cancel=true;return;}ReleaseKey();timer.Stop();};
        FormClosed+=(s,e)=>{timer.Dispose();};
        RefreshList(null);
        status.Text="点「启动无限」直接进入游戏。到登录页后校准输入框，再选账号点「准备填写」。保存账号不会自动提交。";
    }
    LoginBook.Entry Selected {get{return list.SelectedItems.Count==1?(LoginBook.Entry)list.SelectedItems[0].Tag:null;}}
    void RefreshList(LoginBook.Entry select){
        list.BeginUpdate();list.Items.Clear();
        foreach(var item in book.Entries){
            if(!item.Match(query.Text.Trim()))continue;
            var row=new ListViewItem(new[]{item.Name,item.Note,item.Saved?"本机加密":"手动输入"}){Tag=item};
            list.Items.Add(row);
            if(item==select){row.Selected=true;row.Focused=true;row.EnsureVisible();}
        }
        list.EndUpdate();
        count.Text="显示 "+list.Items.Count+" / "+book.Entries.Count+" 个账号";
        position.Text=book.Positions==null?"未校准":"已校准  "+book.Positions.Size.Width+" × "+book.Positions.Size.Height;
        EnableActions();
    }
    void EnableActions(){
        bool idle=seq==null && !opening;
        query.Enabled=list.Enabled=rememberOpen.Enabled=launch.Enabled=learn.Enabled=add.Enabled=idle;
        edit.Enabled=remove.Enabled=idle && Selected!=null;
        prepare.Enabled=edit.Enabled && book.Positions!=null;
        cancel.Enabled=seq!=null;
    }
    async Task LaunchForever(){
        opening=true;EnableActions();
        status.Text="正在通过官方组件启动无限，请勿重复启动。";
        try{
            status.Text=await Task.Run(()=>{
                var a=new Installer(root,source,null);
                a.Run("play");return a.Result;
            });
        }catch(Exception){status.Text="请从官方启动器点击 Play，登录助手可继续使用。";}
        finally{opening=false;EnableActions();}
    }
    void Delete(){
        var entry=Selected;if(entry==null)return;
        if(MessageBox.Show(this,"从本机移除账号「"+entry.Name+"」及其已存密码？","删除账号",
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        try{book.Remove(entry);RefreshList(null);status.Text="已移除本机记录。";}
        catch(Exception){status.Text="移除失败。请重新打开助手核对记录。";}
    }
    void Edit(LoginBook.Entry row){
        using(var editor=new Form{Text=row==null?"新增账号":"编辑账号",ClientSize=new Size(480,331),
            Font=Font,BackColor=Ink,ForeColor=Light,StartPosition=FormStartPosition.CenterParent,
            AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,
            MaximizeBox=false,MinimizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
            var fields=new TextBox[3];
            for(int i=0;i<3;i++){
                string label=new[]{"账号","备注","密码"}[i];
                editor.Controls.Add(new Label{Text=label,Location=new Point(20,24+i*44),Size=new Size(60,30)});
                fields[i]=new TextBox{AccessibleName=label,MaxLength=128,Location=new Point(82,20+i*44),Width=372,
                    UseSystemPasswordChar=i==2,AllowDrop=false};
                editor.Controls.Add(fields[i]);
            }
            if(row!=null){fields[0].Text=row.Name;fields[1].Text=row.Note;}
            var keep=new CheckBox{Text="在本机加密保存密码（可选）",AutoSize=true,Location=new Point(81,148),Checked=row!=null&&row.Saved};
            editor.Controls.Add(keep);fields[2].Enabled=keep.Checked;
            keep.CheckedChanged+=(s,e)=>{fields[2].Clear();fields[2].Enabled=keep.Checked;if(keep.Checked)fields[2].Focus();};
            var help=new Label{ForeColor=Muted,Location=new Point(20,184),Size=new Size(435,80),Text=row!=null&&row.Saved?
                "密码留空会保留原密码。取消勾选并保存即可移除密码。更改账号名时请重新输入密码。":
                "默认只保存账号和备注。勾选后请在密码栏输入密码。使用当前 Windows 用户加密，只有你确认时才填写。"};
            editor.Controls.Add(help);
            var ok=MakeButton("保存",110,true);ok.Location=new Point(344,274);
            var back=MakeButton("取消",110);back.Location=new Point(224,274);back.DialogResult=DialogResult.Cancel;
            editor.Controls.AddRange(new Control[]{back,ok});editor.CancelButton=back;
            ok.Click+=(s,e)=>{
                try{
                    var saved=book.Save(row,fields[0].Text,fields[1].Text,keep.Checked,fields[2].Text);
                    query.Clear();RefreshList(saved);status.Text="已保存本机账号。";
                    editor.DialogResult=DialogResult.OK;
                }catch(ArgumentException ex){help.Text=ex.Message;}
                catch(Exception){help.Text="保存失败。原资料未被覆盖，请重新打开助手后重试。";}
                finally{fields[2].Clear();}
            };
            editor.FormClosing+=(s,e)=>fields[2].Clear();
            editor.ShowDialog(this);
        }
    }
    void Begin(bool learning){
        if(seq!=null || opening)return;
        pending=learning?null:Selected;
        if(!learning && (pending==null || book.Positions==null))return;
        var prompt=learning?"请切回游戏登录页。先点击账号框中央并保持鼠标位置，按 F8。再点击密码框中央并按 F9。校准不会输入文字。":
            "准备填写「"+pending.Name+"」。请确认处于登录页，两个输入框均已清空。\r\n点击账号框中央并按 F8。"+
            (pending.Saved?"核对账号后点击密码框中央，确认光标在密码框内再按 F9。焦点错误可能导致密码明文显示。":"密码由你手动输入。")+
            "\r\n按键后会立即填写对应字段。位置不确定时请取消。最后由你手动提交。";
        if(MessageBox.Show(this,prompt,learning?"校准输入框":"确认本次填写",MessageBoxButtons.OKCancel,
            MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.OK){pending=null;return;}
        seq=new LoginSequence(learning,book.Positions,pending!=null&&pending.Saved);
        clock.Restart();timer.Start();EnableActions();Bind();
    }
    void Bind(){
        int key=seq.Key;
        int next=4500+key;
        if(!RegisterHotKey(Handle,next,0x4000,(uint)(key==8?Keys.F8:Keys.F9))){
            Stop("F"+key+" 被其他程序占用，请手动输入。");return;
        }
        keyId=next;
        currentInstruction=(seq.Learning?"校准":"填写")+"  ·  请在游戏中点击"+(key==8?"账号":"密码")+
            "框中央，保持鼠标位置，按 F"+key+" 确认。";
        Countdown();
    }
    void Countdown(){status.Text=currentInstruction+"\r\n剩余 "+Math.Max(0,45-clock.ElapsedMilliseconds/1000)+" 秒。返回助手可取消。";}
    void ReleaseKey(){
        if(keyId!=0){int id=keyId;keyId=0;UnregisterHotKey(Handle,id);}
    }
    void Stop(string msg){
        ReleaseKey();timer.Stop();clock.Reset();pending=null;seq=null;EnableActions();status.Text=msg;
    }
    protected override void WndProc(ref Message m){
        if(m.Msg!=0x0312){base.WndProc(ref m);return;}
        if(seq==null || keyId==0 || m.WParam.ToInt64()!=keyId)return;
        int key=keyId-4500;ReleaseKey();
        try{
            var p=target.Capture();
            bool more=seq.Confirm(key,clock.ElapsedMilliseconds,p,password=>{
                if(password)book.WithSecret(pending,value=>target.Write(p,value));
                else target.Write(p,pending.Name.ToCharArray());
            });
            if(more){Bind();return;}
            if(seq.Learning){
                book.Calibrate(seq.Learned);Stop("已校准。分辨率、界面缩放或语言更改后请重新校准。");RefreshList(null);
            }else Stop("已发送填写请求。请核对游戏里的内容，手动补充或清空有误的字段，再自行提交。");
        }catch(Exception){
            Stop("已停止。请检查游戏目录、登录页、鼠标位置和窗口大小。可能已部分填写，请核对并手动完成。");
        }
    }
}
#endif
