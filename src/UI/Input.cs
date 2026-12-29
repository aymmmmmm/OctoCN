#if !TEST
using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class Window {
    // All rows are custom drawn in the same HWND. A Windows double-click
    // alone cannot prove that both releases belong to the same account.
    string clickedRow="";
    LoginBook clickedBook;
    ClientProfile clickedClient;
    LoginBook.Entry clickedEntry;
    bool doublePress;
    void ForgetClick(){
        clickedRow="";clickedBook=null;clickedClient=null;clickedEntry=null;doublePress=false;
    }
    protected override void OnDeactivate(EventArgs e){ForgetClick();base.OnDeactivate(e);}
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        if(dragging){
            var p=Cursor.Position;
            Location=new Point(windowFrom.X+p.X-dragFrom.X,windowFrom.Y+p.Y-dragFrom.Y);return;
        }
        if(down.StartsWith("pick:") && data.Drag<0 && e.Button==MouseButtons.Left &&
            (Math.Abs(e.X-accountFrom.X)>6 || Math.Abs(e.Y-accountFrom.Y)>6)){
            data.Drag=int.Parse(down.Substring(5));Invalidate();
        }
        var where=view.At(Logical(e.Location));
        if(where==hovered)return;
        hovered=where;
        Cursor=where==""?Cursors.Default:where=="search"?Cursors.IBeam:data.Drag>=0?Cursors.SizeAll:Cursors.Hand;
        Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hovered="";Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left || data.Busy){ForgetClick();return;}
        Point p=Logical(e.Location);string id=view.At(p);
        if(e.Clicks!=2 || id!=clickedRow)ForgetClick();
        doublePress=e.Clicks==2 && clickedRow!="" && id==clickedRow;
        if(id!="search")EndInput();
        focused="";
        if(id=="" && p.Y<73 && data.Popup==""){
            dragFrom=Cursor.Position;windowFrom=Location;dragging=true;Capture=true;return;
        }
        down=id;accountFrom=e.Location;
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Left || data.Busy)return;
        string action=down;down="";
        if(dragging){dragging=false;Capture=false;return;}
        string dest=view.At(Logical(e.Location));
        if(data.Drag>=0){
            ForgetClick();
            int from=data.Drag;data.Drag=-1;
            if(dest.StartsWith("pick:") && data.Popup=="" && data.Page==0)data.Reorder(from,int.Parse(dest.Substring(5)));
            SyncView();return;
        }
        if(action=="" || dest!=action){ForgetClick();Invalidate();return;}
        if(!action.StartsWith("pick:")){Run(action);return;}
        int row=int.Parse(action.Substring(5));
        if(!data.Visible.Skip(data.PageNum*4).Take(4).Contains(row)){ForgetClick();return;}
        if(doublePress && clickedRow==action && clickedBook==data.Book && clickedClient==data.Client &&
           clickedEntry==data.Selected && clickedEntry==data.Entry(row)){
            Run("quick:"+row);return;
        }
        Run(action);
        clickedRow=action;clickedBook=data.Book;clickedClient=data.Client;clickedEntry=data.Selected;
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);
        if(!Capture){dragging=false;if(data!=null)data.Drag=-1;}
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        ForgetClick();base.OnMouseWheel(e);
        if(data.Popup=="" && data.Page==0 && data.Visible.Count>4 && data.Drag<0)Run(e.Delta>0?"prev":"next");
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
        ForgetClick();
        if(data.Busy){
            if(keyData==Keys.Escape && quickLaunching){
                quickLaunching=false;data.Message="已取消快捷登录，等待官方启动完成。";Invalidate();
            }
            return true;
        }
        if(keyData==Keys.Escape){
            if(data.Popup!="")Run("cancel");
            else if(input.Visible){EndInput();focused="";Invalidate();}
            else if(data.HasHelp)Run("back");
            else if(data.Page==0 && (data.Query!=""||data.Filter!=""))Run("clear");
            else if(data.Page!=0)Run("tab:0");
            return true;
        }
        if(keyData==Keys.F1 && data.CanHelp){Run("guideKey");return true;}
        if(data.HasHelp && data.Popup=="" && (keyData==Keys.Up || keyData==Keys.Down)){
            int d=keyData==Keys.Up?-1:1;
            Run("topic:"+((data.Topic+Guide.All.Length+d)%Guide.All.Length));return true;
        }
        if(keyData==(Keys.Control|Keys.F) && data.Page==0 && data.Popup==""){BeginInput();return true;}
        if(data.Popup=="edit"||data.Popup=="rename"){
            if(keyData==Keys.Enter){Run(data.Popup=="edit"?"save":"saveTitle");return true;}
            return base.ProcessCmdKey(ref msg,keyData);
        }
        if(data.Page==0 && data.Popup=="" && !input.Visible && (keyData==Keys.PageDown||keyData==Keys.PageUp)){
            Run(keyData==Keys.PageDown?"next":"prev");return true;
        }
        if(keyData==Keys.Tab || keyData==(Keys.Tab|Keys.Shift)){
            var list=view.Hits.Select(a=>a.Id).Where(a=>a!="close"&&a!="min").Distinct().ToList();
            if(list.Count==0)return true;
            int i=list.IndexOf(focused),step=keyData==Keys.Tab?1:-1;
            EndInput();
            focused=list[i<0?(step>0?0:list.Count-1):(i+step+list.Count)%list.Count];
            if(focused=="search")BeginInput();
            Invalidate();return true;
        }
        if(keyData==Keys.Enter || (keyData==Keys.Space && !input.Visible)){
            if(input.Visible){var matches=data.Visible;Run(matches.Count>0?"pick:"+matches[0]:"clear");}
            else if(focused!="")Run(focused);
            else if(data.Popup=="" && data.Page==0)Run("primary");
            return true;
        }
        return base.ProcessCmdKey(ref msg,keyData);
    }
}
#endif
