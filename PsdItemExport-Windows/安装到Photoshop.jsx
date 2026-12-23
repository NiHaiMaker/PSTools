#target photoshop
(function(){
    function n32(n){return String.fromCharCode((n>>>24)&255,(n>>>16)&255,(n>>>8)&255,n&255);}
    function str(s){return n32(s.length)+s;}
    function uni(s){
        var bytes=n32(s.length+1);
        for(var i=0;i<s.length;i++)bytes+=String.fromCharCode(s.charCodeAt(i)>>8,s.charCodeAt(i)&255);
        return bytes+"\x00\x00";
    }
    var setName="物品快速导出",actionName="描边并导出 PNG",c=charIDToTypeID;
    function exists(){
        var ref=new ActionReference();
        ref.putName(c("Actn"),actionName);
        ref.putName(c("ASet"),setName);
        try{executeActionGet(ref);return true;}catch(e){return false;}
    }
    function install(){
        if($.os.toLowerCase().indexOf("windows")<0)throw Error("仅支持 Windows 64 位。");
        var base=$.getenv("LOCALAPPDATA");
        if(!base)throw Error("找不到当前用户的本地应用目录。");
        var folder=new Folder(base+"/PsdItemExport");
        if(!folder.exists && !folder.create())throw Error("无法创建安装目录。");
        var source=File($.fileName).parent;
        var names=["ItemExport.exe","Launch.jsx"];
        for(var i=0;i<names.length;i++){
            var from=File(source.fsName+"/"+names[i]), to=File(folder.fsName+"/"+names[i]);
            if(!from.exists)throw Error("请将 ZIP 完整解压后再安装，缺少 "+names[i]);
            if(from.fsName!=to.fsName && !from.copy(to.fsName))throw Error("请关闭物品快速导出窗口，再重新安装。无法写入 "+names[i]);
        }
        var d=new ActionDescriptor();
        d.putPath(c("jsCt"),new File(folder.fsName+"/Launch.jsx"));
        d.putString(c("jsMs"),"undefined");
        var bytes=n32(16)+uni(setName)+"\x01"+n32(1)+n32(0)+"\x00\x04"+uni(actionName)+"\x00"+n32(1)
                +n32(65536)+"TEXT"+str("AdobeScriptAutomation Scripts")+str("Scripts")+n32(-1)+d.toStream().substring(4);
        var atn=new File(folder.fsName+"/"+setName+".atn");
        atn.encoding="BINARY";
        if(!atn.open("w"))throw Error("无法写入动作文件。");
        var ok=atn.write(bytes);
        atn.close();
        if(!ok || atn.length!=bytes.length)throw Error("动作文件不完整。");
        if(!exists())app.load(atn);
        if(!exists())throw Error("动作载入失败，请在动作面板中手动载入 "+atn.fsName);
        return "安装完成。打开已保存的 PSD，选择「窗口 → 动作」，展开「物品快速导出」，选中「描边并导出 PNG」，点底部播放按钮。";
    }
    try{alert(install());}catch(e){alert("安装未完成\n"+e.message);}
})();
