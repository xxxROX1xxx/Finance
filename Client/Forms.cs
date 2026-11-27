using System.Globalization;

namespace Finance;

static class Program
{
    [STAThread] static void Main()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        ApplicationConfiguration.Initialize();
        string address = "http://localhost:5000";
        while (true)
        {
            using var login = new LoginForm(address);
            if (login.ShowDialog() != DialogResult.OK) break;
            address = login.Address;
            using var api = login.Api!;
            using var main = new MainForm(api, login.User!);
            Application.Run(main);
            if (!main.Logout) break;
        }
    }
}

static class UI
{
    public static readonly Color Green=Color.FromArgb(23,105,79), Ink=Color.FromArgb(31,53,58), Paper=Color.FromArgb(245,248,247);
    public static string Label(string key)=>key switch {
        "cash"=>"Наличные","card"=>"Карта","deposit"=>"Вклад","expense"=>"Расход","income"=>"Доход","transfer_in"=>"Перевод · входящий","transfer_out"=>"Перевод · исходящий","admin"=>"Администратор","user"=>"Пользователь",_=>key };
    public static Button Button(string text,bool accent=false)
    {
        var b=new Button { Text=text, AutoSize=true,Height=34,Padding=new Padding(9,2,9,2),FlatStyle=FlatStyle.Flat,BackColor=accent?Green:Color.White,ForeColor=accent?Color.White:Ink,Cursor=Cursors.Hand };
        b.FlatAppearance.BorderColor=accent?Green:Color.Silver;
        return b;
    }
    public static Label Text(string text,int size=10,bool bold=false)=>new() {Text=text,AutoSize=true,ForeColor=Ink,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),Anchor=AnchorStyles.Left};
    public static ComboBox Combo()=>new() {DropDownStyle=ComboBoxStyle.DropDownList,Width=148};
    public static Row Option(string id,string name)=>Row.Of(("id",id),("name",name));
    public static void Options(ComboBox box,IEnumerable<Row> list,string id="")
    {
        box.Items.Clear(); foreach(var item in list) box.Items.Add(item);
        if(box.Items.Count>0) box.SelectedIndex=Math.Max(0,box.Items.Cast<Row>().ToList().FindIndex(x=>x.Id==id));
    }
    public static string Id(ComboBox box)=>(box.SelectedItem as Row)?.Id ?? "";
    public static void Init(Form f,string title)
    {
        f.Text=title; f.Font=new Font("Segoe UI",10); f.ForeColor=Ink; f.BackColor=Paper;
        f.StartPosition=FormStartPosition.CenterScreen; f.AutoScaleMode=AutoScaleMode.Dpi;
    }
    public static void Error(Form owner,Exception e)=>MessageBox.Show(owner,e.Message,"Финансы",MessageBoxButtons.OK,MessageBoxIcon.Warning);
}

sealed class LoginForm : Form
{
    public IFinanceApi? Api { get; private set; }
    public Row? User { get; private set; }
    public string Address { get; private set; }

    public LoginForm(string serverAddress)
    {
        Address = serverAddress;
        UI.Init(this, "Финансы · Вход");
        ClientSize = new Size(438, 370);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;

        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(30, 18, 30, 12)
        };
        Controls.Add(panel);
        panel.Controls.Add(UI.Text("Личные финансы", 22, true));

        void Field(string caption, Control control)
        {
            panel.Controls.Add(UI.Text(caption));
            control.Width = 359;
            control.Margin = new Padding(3, 2, 3, 8);
            panel.Controls.Add(control);
        }

        var address = new TextBox { Text = serverAddress };
        var username = new TextBox();
        var password = new TextBox { UseSystemPasswordChar = true };
        Field("Адрес сервера", address);
        Field("Логин", username);
        Field("Пароль", password);

        var signIn = UI.Button("Войти", true);
        panel.Controls.Add(signIn);
        AcceptButton = signIn;
        var error = UI.Text("", 9);
        error.MaximumSize = new Size(350, 65);
        error.ForeColor = Color.Firebrick;
        panel.Controls.Add(error);

        bool signingIn = false;
        FormClosing += (_, e) => e.Cancel = signingIn;
        signIn.Click += async (_, _) =>
        {
            var input = address.Text.Trim();
            if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("http" or "https") || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            {
                error.Text = "Введите HTTP- или HTTPS-адрес сервера.";
                address.Focus();
                return;
            }
            if (string.IsNullOrWhiteSpace(username.Text) || password.Text.Length == 0)
            {
                error.Text = "Введите логин и пароль.";
                return;
            }

            signingIn = true;
            panel.Enabled = false;
            error.Text = "";
            IFinanceApi? session = null;
            try
            {
                session = new RealApi(input);
                User = await session.Login(username.Text.Trim(), password.Text);
                Api = session;
                Address = input;
            }
            catch (Exception ex)
            {
                session?.Dispose();
                error.Text = ex.Message;
            }
            finally
            {
                signingIn = false;
                panel.Enabled = true;
            }
            if (Api != null) DialogResult = DialogResult.OK;
        };
        Shown += (_, _) => username.Focus();
    }
}

abstract class Editor : Form
{
    readonly TableLayoutPanel fields=new(){Dock=DockStyle.Fill,AutoSize=true,ColumnCount=2,Padding=new Padding(16)};
    readonly ErrorProvider errors=new();
    public Row Data {get;private set;}=new();
    protected Editor(string title)
    {
        UI.Init(this,title); StartPosition=FormStartPosition.CenterParent; FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=false; MinimizeBox=false; AutoSize=true; AutoSizeMode=AutoSizeMode.GrowAndShrink;
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,155)); fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,268));
        Controls.Add(fields); errors.ContainerControl=this;
    }
    protected T Field<T>(string label,T control) where T:Control
    {
        int i=fields.RowCount++; fields.RowStyles.Add(new RowStyle(SizeType.AutoSize)); fields.Controls.Add(UI.Text(label),0,i);
        control.Width=240; control.Margin=new Padding(3,5,16,5); fields.Controls.Add(control,1,i); return control;
    }
    protected ComboBox Choice(string label,IEnumerable<Row> values,string selected="")
    { var c=Field(label,UI.Combo()); UI.Options(c,values,selected); return c; }
    protected ComboBox Codes(string label,string[] values,string selected)=>Choice(label,values.Select(k=>UI.Option(k,UI.Label(k))),selected);
    protected TextBox Input(string label,string value)=>Field(label,new TextBox{Text=value});
    protected NumericUpDown Number(string label,decimal value,bool signed=false)
        =>Field(label,new NumericUpDown{DecimalPlaces=2,ThousandsSeparator=true,Maximum=9999999999.99m,Minimum=signed?-9999999999.99m:0,Value=value});
    protected DateTimePicker Date(string label,string value,bool month=false)
        =>Field(label,new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat=month?"MMMM yyyy":"dd.MM.yyyy",ShowUpDown=month,Value=DateTime.TryParse(value.Length==7?value+"-01":value,out var d)?d:DateTime.Today});
    protected static string Required(Control c)
    {
        var value=c is ComboBox box ? UI.Id(box) : c.Text.Trim();
        if(value.Length==0) {c.Focus();throw new Exception("Заполните поле.");} return value;
    }
    protected static decimal Positive(NumericUpDown n) {if(n.Value<=0){n.Focus();throw new Exception("Сумма должна быть больше нуля.");}return n.Value;}
    protected void Finish(Func<Row> read)
    {
        var buttons=new FlowLayoutPanel{AutoSize=true,WrapContents=false}; var ok=UI.Button("Сохранить",true); var cancel=UI.Button("Отмена"); buttons.Controls.AddRange([ok,cancel]);
        fields.Controls.Add(buttons,1,fields.RowCount++); cancel.DialogResult=DialogResult.Cancel; AcceptButton=ok; CancelButton=cancel;
        ok.Click+=(_,_)=>{errors.Clear();try {Data=read();DialogResult=DialogResult.OK;}catch(Exception ex){errors.SetError(ActiveControl??ok,ex.Message);UI.Error(this,ex);}};
    }
    protected override void Dispose(bool disposing){if(disposing)errors.Dispose();base.Dispose(disposing);}
}

sealed class AccountForm : Editor
{
    public AccountForm(Row r):base("Счёт")
    {
        var name=Input("Название",r.S("name")); var type=Codes("Тип",["card","cash","deposit"],r.S("type")); var currency=Input("Валюта",r.S("currency")==""?"RUB":r.S("currency"));
        var balance=Number("Начальный баланс",r.Money("initialBalance"),true); var minus=Field("Разрешить минус",new CheckBox{Checked=r.Flag("allowOverdraft")});
        Finish(()=>{var code=Required(currency).ToUpperInvariant(); if(!System.Text.RegularExpressions.Regex.IsMatch(code,"^[A-Z]{3}$")) throw new Exception("Введите трёхбуквенный код валюты, например RUB.");
            return Row.Of(("name",Required(name)),("type",Required(type)),("currency",code),("initialBalance",balance.Value),("allowOverdraft",minus.Checked));});
    }
}
sealed class CategoryForm : Editor
{
    public CategoryForm(Row r,List<Row> categories):base("Категория")
    {
        var name=Input("Название",r.S("name")); var kind=Codes("Тип",["expense","income"],r.S("kind")); var parent=Choice("Родитель",[]);
        
        void Fill()=>UI.Options(parent,new[]{UI.Option("","Без родителя")}.Concat(categories.Where(c=>c.S("kind")==UI.Id(kind)&&c.Id!=r.Id)),r.S("parentId"));
        Fill();kind.SelectedIndexChanged+=(_,_)=>Fill();
        Finish(()=>Row.Of(("name",Required(name)),("kind",Required(kind)),("parentId",UI.Id(parent)==""?null:UI.Id(parent))));
    }
}
sealed class OperationForm : Editor
{
    public OperationForm(Row r,List<Row> accounts,List<Row> categories):base("Операция")
    {
        var type=Codes("Тип",["expense","income"],r.S("type"));var account=Choice("Счёт",accounts,r.S("accountId"));var category=Choice("Категория",[]);
        void Fill()=>UI.Options(category,categories.Where(x=>x.S("kind")==UI.Id(type)),r.S("categoryId"));
        Fill();type.SelectedIndexChanged+=(_,_)=>Fill();
        var n=Number("Сумма",r.Money("amount"));var date=Date("Дата",r.S("date"));var note=Input("Комментарий",r.S("comment"));
        Finish(()=>Row.Of(("type",Required(type)),("accountId",Required(account)),("categoryId",Required(category)),("amount",Positive(n)),("date",date.Value.ToString("yyyy-MM-dd")),("comment",note.Text.Trim())));
    }
}
sealed class TransferForm : Editor
{
    public TransferForm(List<Row> accounts):base("Перевод между счетами")
    {
        var from=Choice("Откуда",accounts);var to=Choice("Куда",[]);
        void Fill()=>UI.Options(to,accounts.Where(x=>x.Id!=UI.Id(from)&&x.S("currency")==((Row?)from.SelectedItem)?.S("currency")));
        Fill();from.SelectedIndexChanged+=(_,_)=>Fill();var n=Number("Сумма",0);var date=Date("Дата","");var note=Input("Комментарий","");
        Finish(()=>Row.Of(("fromAccountId",Required(from)),("toAccountId",Required(to)),("amount",Positive(n)),("date",date.Value.ToString("yyyy-MM-dd")),("comment",note.Text.Trim())));
    }
}
sealed class BudgetForm : Editor
{
    public BudgetForm(Row r,List<Row> categories,string month):base("Бюджет на месяц")
    {
        var c=Choice("Категория",categories.Where(x=>x.S("kind")=="expense"),r.S("categoryId"));
        var d=Date("Месяц",month,true);var n=Number("Лимит",r.Money("limit"));
        if(r.Id!=""){c.Enabled=false;d.Enabled=false;}
        Finish(()=>Row.Of(("categoryId",Required(c)),("month",d.Value.ToString("yyyy-MM")),("amountLimit",Positive(n))));
    }
}
sealed class UserForm : Editor
{
    public UserForm(Row r):base("Пользователь")
    {
        var name=Input("Логин",r.S("username"));name.ReadOnly=r.Id!="";
        var pwd=Input(r.Id==""?"Пароль":"Новый пароль","");pwd.UseSystemPasswordChar=true;
        var role=Codes("Роль",["user","admin"],r.S("role"));var active=Field("Активен",new CheckBox{Checked=r.Id==""||r.Flag("isActive")});
        Finish(()=>{var data=Row.Of(("role",Required(role)),("isActive",active.Checked));
            if(r.Id=="")data["username"]=Required(name); if(r.Id=="" || pwd.Text!="")data["password"]=Required(pwd);return data;});
    }
}

sealed class MainForm : Form
{
    readonly IFinanceApi api;
    readonly TabControl tabs=new(){Dock=DockStyle.Fill,Padding=new Point(18,8)};
    readonly Dictionary<string,DataGridView> grids=new();
    readonly Dictionary<string,FlowLayoutPanel> filters=new();
    readonly Label status=UI.Text("");
    readonly Button logout=UI.Button("Выйти");
    List<Row> accounts=[], categories=[];
    readonly ComboBox filterAccount=UI.Combo(),filterCategory=UI.Combo(),filterType=UI.Combo(),report=UI.Combo();
    readonly CheckBox children=new(){Text="С подкатегориями",AutoSize=true,Checked=true};
    readonly DateTimePicker opFrom=Picker(),opTo=Picker(),reportFrom=Picker(),reportTo=Picker(),budgetMonth=Picker(true);
    public bool Logout {get;private set;}
    static DateTimePicker Picker(bool month=false)=>new(){Width=month?145:112,Format=DateTimePickerFormat.Custom,CustomFormat=month?"MMMM yyyy":"dd.MM.yyyy",ShowUpDown=month,Value=DateTime.Today};
    string Section=>tabs.SelectedTab?.Name??"accounts";
    public MainForm(IFinanceApi service,Row user)
    {
        api=service;UI.Init(this,"Личные финансы");ClientSize=new Size(1140,665);MinimumSize=new Size(880,565);
        var header=new TableLayoutPanel{Dock=DockStyle.Top,Height=76,ColumnCount=3,Padding=new Padding(16,8,16,8),BackColor=Color.White};
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));header.Controls.Add(UI.Text("Личные финансы",21,true));
        header.Controls.Add(UI.Text(user.S("username")+"   ·   "+UI.Label(user.S("role"))+"   ")); header.Controls.Add(logout);logout.Anchor=AnchorStyles.Right;
        logout.Click+=(_,_)=>{Logout=true;Close();};
        status.Dock=DockStyle.Bottom;status.AutoSize=false;status.Height=33;status.Padding=new Padding(18,5,0,0);
        Controls.Add(tabs);Controls.Add(header);Controls.Add(status);
        foreach(var (key,title) in new[]{("accounts","Счета"),("operations","Операции"),("categories","Категории"),("budgets","Бюджеты"),("reports","Отчёты"),("admin/users","Пользователи")})
            if(key!="admin/users" || user.S("role")=="admin") Page(key,title);
        opFrom.Value=reportFrom.Value=DateTime.Today.AddMonths(-2).AddDays(1-DateTime.Today.Day);
        void Filter(string section,string title,Control c){var bar=filters[section];if(title!="")bar.Controls.Add(UI.Text(title));bar.Controls.Add(c);}
        Filter("operations","С",opFrom);Filter("operations","по",opTo);Filter("operations","Счёт",filterAccount);Filter("operations","Категория",filterCategory);
        Filter("operations","Тип",filterType);UI.Options(filterType,new[]{UI.Option("","Все типы")}.Concat(new[]{"income","expense","transfer_in","transfer_out"}.Select(t=>UI.Option(t,UI.Label(t)))));
        Filter("operations","",children);Filter("budgets","Месяц",budgetMonth);
        UI.Options(report,[UI.Option("by-category","По категориям"),UI.Option("by-month","По месяцам"),UI.Option("overruns","Превышения бюджетов")]);report.Width=224;
        Filter("reports","Отчёт",report);Filter("reports","С",reportFrom);Filter("reports","по",reportTo);
        foreach(var section in new[]{"operations","budgets","reports"}) {var go=UI.Button("Показать");filters[section].Controls.Add(go);go.Click+=async(_,_)=>await Run(Reload);}
        tabs.SelectedIndexChanged+=async(_,_)=>await Run(Reload); Shown+=async(_,_)=>await Run(Reload);
    }
    void Page(string key,string title)
    {
        var page=new TabPage(title){Name=key,Padding=new Padding(14),BackColor=UI.Paper}; tabs.TabPages.Add(page);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3};layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));page.Controls.Add(layout);
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true};var bar=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,Padding=new Padding(0,2,0,6)};
        filters[key]=bar;layout.Controls.Add(actions,0,0);layout.Controls.Add(bar,0,1);
        void Action(string name,Func<Task> task,bool primary=false){var b=UI.Button(name,primary);actions.Controls.Add(b);b.Click+=async(_,_)=>await Run(task);}
        if(key!="reports")
        {
            Action("Добавить",()=>Edit(false),true);Action("Изменить",()=>Edit(true));
            if(key=="operations")Action("Перевести",Transfer);
            if(key!="admin/users")Action("Удалить",Delete);
        }
        Action("Обновить",Reload);
        var g=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,RowHeadersVisible=false,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,GridColor=Color.Gainsboro,EnableHeadersVisualStyles=false};
        g.RowTemplate.Height=34;g.ColumnHeadersHeight=37;g.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(224,235,231);g.ColumnHeadersDefaultCellStyle.ForeColor=UI.Ink;
        g.DefaultCellStyle.SelectionBackColor=Color.FromArgb(204,227,220);g.DefaultCellStyle.SelectionForeColor=UI.Ink;
        g.DefaultCellStyle.Padding=new Padding(5,0,2,0);g.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(248,250,249);
        if(key=="budgets") g.CellPainting+=Progress;
        grids[key]=g;layout.Controls.Add(g,0,2);
    }
    static void Progress(object? sender,DataGridViewCellPaintingEventArgs e)
    {
        if(e.RowIndex<0 || e.ColumnIndex<0 || sender is not DataGridView g || g.Columns[e.ColumnIndex].Name!="percent" || g.Rows[e.RowIndex].Tag is not Row row)return;
        decimal p=row.Money("percent");e.PaintBackground(e.ClipBounds,true);var bounds=Rectangle.Inflate(e.CellBounds,-6,-7);
        e.Graphics!.FillRectangle(Brushes.WhiteSmoke,bounds);
        using var brush=new SolidBrush(p<80?Color.FromArgb(171,217,190):p<=100?Color.Khaki:Color.LightCoral);
        e.Graphics.FillRectangle(brush,bounds.X,bounds.Y,(int)(bounds.Width*Math.Clamp(p,0,100)/100),bounds.Height);
        TextRenderer.DrawText(e.Graphics,p.ToString("0.#")+" %",g.Font,bounds,UI.Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);e.Handled=true;
    }
    bool busy;
    async Task Run(Func<Task> action)
    {
        if(busy)return;busy=true;tabs.Enabled=false;logout.Enabled=false;UseWaitCursor=true;
        try{await action();}catch(Exception ex){status.Text="Ошибка · "+ex.Message;UI.Error(this,ex);}
        finally{busy=false;tabs.Enabled=true;logout.Enabled=true;UseWaitCursor=false;}
    }
    static string Day(DateTimePicker d)=>d.Value.ToString("yyyy-MM-dd");
    static string Range(DateTimePicker a,DateTimePicker b)
    {if(a.Value.Date>b.Value.Date)throw new Exception("Начало периода должно быть раньше окончания или совпадать с ним.");return "from="+Day(a)+"&to="+Day(b);}
    async Task Reload()
    {
        var key=Section;string path=key;
        accounts=await api.Get("accounts");categories=await api.Get("categories");
        if(key=="operations")
        {
            void Fill(ComboBox c,List<Row> source,string label){string old=UI.Id(c);UI.Options(c,new[]{UI.Option("",label)}.Concat(source),old);}
            Fill(filterAccount,accounts,"Все счета");Fill(filterCategory,categories,"Все категории");
            path+="?"+Range(opFrom,opTo)+"&includeChildren="+(children.Checked?"true":"false");
            foreach(var (param,c) in new[]{("accountId",filterAccount),("categoryId",filterCategory),("type",filterType)}) if(UI.Id(c)!="")path+="&"+param+"="+Uri.EscapeDataString(UI.Id(c));
        }
        if(key=="budgets")path+="?month="+budgetMonth.Value.ToString("yyyy-MM");
        string kind=UI.Id(report);
        if(key=="reports")
        {
            var dates=Range(reportFrom,reportTo);
            path+="/"+kind+"?"+(kind=="overruns"?"fromMonth="+Day(reportFrom)[..7]+"&toMonth="+Day(reportTo)[..7]:dates);
        }
        var data=key switch{"accounts"=>accounts,"categories"=>categories,_=>await api.Get(path)};
        if(key=="categories")data=CategoryTree();
        var columns=(key=="reports"?kind:key) switch{
            "accounts"=>"name:Название|type:Тип|currency:Валюта|initialBalance:Начальный баланс|balance:Баланс|allowOverdraft:Минус разрешён",
            "categories"=>"treeName:Категория|kind:Тип",
            "operations"=>"date:Дата|accountName:Счёт|categoryName:Категория|type:Операция|amount:Сумма|comment:Комментарий",
            "budgets"=>"categoryName:Категория|month:Месяц|limit:Лимит|spent:Потрачено|remaining:Остаток|percent:Использовано",
            "by-category"=>"name:Категория|kind:Тип|amount:Сумма",
            "by-month"=>"month:Месяц|income:Доход|expense:Расход|balance:Конечный баланс",
            "overruns"=>"month:Месяц|categoryName:Категория|limit:Лимит|spent:Потрачено|remaining:Остаток",
            _=>"username:Логин|role:Роль|isActive:Активен"};
        var grid=grids[key];grid.Rows.Clear();grid.Columns.Clear();
        foreach(var spec in columns.Split('|')){var parts=spec.Split(':');grid.Columns.Add(parts[0],parts[1]);}
        foreach(var r in data)
        {
            object Format(string k)=>k switch{
                "amount" or "initialBalance" or "balance" or "limit" or "spent" or "remaining" or "income" or "expense"=>r.S(k)=="" ? "—" : r.Money(k).ToString("N2"),
                "allowOverdraft" or "isActive"=>r.Flag(k)?"Да":"Нет",
                "date" when DateTime.TryParse(r.S(k),out var d)=>d.ToString("dd.MM.yyyy"),
                "kind" or "type" or "role"=>UI.Label(r.S(k)),_=>r.S(k)};
            var idx=grid.Rows.Add(grid.Columns.Cast<DataGridViewColumn>().Select(c=>Format(c.Name)).ToArray());var line=grid.Rows[idx];line.Tag=r;
            if(key=="operations")line.DefaultCellStyle.ForeColor=r.S("type") switch{"income"=>UI.Green,"expense"=>Color.Firebrick,_=>Color.RoyalBlue};
        }
        status.Text=data.Count==0?"Записей нет":"Записей: "+data.Count;
    }
    List<Row> CategoryTree()
    {
        var list=new List<Row>();var seen=new HashSet<string>();
        void Children(string parent,int depth){foreach(var r in categories.Where(x=>x.S("parentId")==parent).OrderBy(x=>x.S("name")))if(seen.Add(r.Id)){r["treeName"]=new string(' ',depth*4)+r.S("name");list.Add(r);Children(r.Id,depth+1);}}
        Children("",0);return list;
    }
    Row Selected()=>grids[Section].CurrentRow?.Tag as Row ?? throw new Exception("Выберите строку в таблице.");
    async Task Edit(bool edit)
    {
        string key=Section;var r=edit?Selected():new Row();
        if(edit && key=="operations" && r.S("transferId")!="")throw new Exception("Для изменения перевода удалите его и создайте заново.");
        using Editor form=key switch{
            "accounts"=>new AccountForm(r),"categories"=>new CategoryForm(r,categories),"operations"=>new OperationForm(r,accounts,categories),
            "budgets"=>new BudgetForm(r,categories,budgetMonth.Value.ToString("yyyy-MM")),_=>new UserForm(r)};
        UseWaitCursor=false;if(form.ShowDialog(this)!=DialogResult.OK)return;
        bool put=edit && key!="budgets";await api.Save(put?"PUT":"POST",key+(put?"/"+r.Id:""),form.Data);
        if(key=="budgets")budgetMonth.Value=DateTime.Parse(form.Data.S("month")[..7]+"-01");
        await Reload();
    }
    async Task Transfer()
    {
        using var form=new TransferForm(accounts);UseWaitCursor=false;if(form.ShowDialog(this)!=DialogResult.OK)return;
        await api.Save("POST","transfers",form.Data);await Reload();
    }
    async Task Delete()
    {
        var row=Selected();bool pair=Section=="operations" && row.S("transferId")!="";
        if(MessageBox.Show(this,pair?"Удалить обе стороны перевода?":"Удалить выбранную запись?","Подтверждение",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        await api.Save("DELETE",pair?"transfers/"+row.S("transferId"):Section+"/"+row.Id);await Reload();
    }
}


