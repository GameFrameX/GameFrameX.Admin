namespace GameFrameX.Application.OwnershipMigration.Grants;

/// <summary>冻结旧版本逐端点的归属集合；只有命中明确方法和路由的动作才能迁移。</summary>
internal static class OwnershipGrantCatalog
{
    internal static readonly Dictionary<string, char> Routes = Build();

    private static Dictionary<string, char> Build()
    {
        var routes = new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in Rows.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split('|');
            foreach (var action in fields[2].Split(','))
            {
                var pair = action.Split(':', 2);
                routes.Add(pair[0] + " api/" + fields[1] + "/" + pair[1], fields[0][0]);
            }
        }
        return routes;
    }

    private const string Rows = @"
A|advertisementcallbackconfig|GET:detail,POST:page,GET:providers,GET:schema,POST:add,POST:delete,POST:update
A|appsignaturekey|POST:page,POST:add,POST:delete,POST:disable,POST:enable,POST:renew,POST:rotate
A|channeldefinition|GET:detail,POST:export,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update,GET:available
A|clientapipolicy|GET:detail,POST:page,POST:add,POST:delete,POST:rotate,POST:update
A|devicegroup|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gameadvertisementreward|GET:detail,POST:export,POST:page,POST:add,POST:delete,POST:update
A|gameannouncement|GET:detail,POST:page,POST:add,POST:delete,POST:dispatchonline,POST:update
A|gameanticheatevent|GET:detail,POST:page,POST:delete,POST:review,POST:submit
A|gameappassetpackage|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gameappassetpackageversion|GET:detail,POST:page,POST:select,POST:add,POST:delete,POST:return,POST:update
A|gameappassetpackageversionhistory|GET:detail,POST:page,POST:add,POST:delete,POST:update
A|gameappdevice|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gameappfeatureswitch|GET:detail,POST:page,POST:add,POST:delete,POST:update
A|gameappopenaccess|POST:page,POST:add,POST:delete,POST:disable,POST:enable,POST:refresh,POST:revoke,POST:update
A|gameapppackage|GET:detail,GET:list,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:setdefault,POST:setstatus,POST:update
A|gameappreleaseversion|GET:detail,POST:page,POST:add,POST:delete,POST:update
A|gameappremoteconfig|GET:detail,POST:page,POST:add,POST:delete,POST:dispatchonline,POST:update
A|gameappremoteconfigkey|GET:detail,POST:page,POST:add,POST:delete,POST:update
A|gameappremoteconfigmode|GET:detail,POST:page,POST:add,POST:delete,POST:update
A|gameappserverconfig|GET:detail,POST:page,POST:add,POST:delete,POST:update
A|gameappversiondefinition|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gamearea|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:disabledelete,POST:open,POST:restart,POST:stop,POST:update
A|gameareaclassify|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gameareamerge|GET:detail,POST:dryrun,POST:page,POST:add,POST:approve,POST:cancel,POST:execute
A|gameareaprovision|GET:preview,GET:status,GET:templates,POST:create,POST:execute
A|gamebannerannouncement|GET:detail,POST:page,POST:add,POST:delete,POST:update
A|gamecommodity|GET:detail,POST:page,POST:add,POST:delete,POST:update
A|gamedockertag|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gamegoods|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gamegoodscatalogue|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gamehome|POST:getonline,POST:onlinetrend,POST:overview
A|gameloginticketkey|GET:detail,POST:page,POST:delete,POST:disable,POST:enable,POST:rotate
A|gamemail|GET:detail,POST:page,POST:add,POST:delete,POST:send,POST:update
A|gamemailcampaign|GET:detail,POST:page,POST:preview,POST:add,POST:delete,POST:dispatchonline,POST:publish,POST:revoke,POST:update
A|gamemailtemplate|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gamemailtemplatecategory|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gameonlineconfigrollout|POST:page,POST:publish,POST:rollback
A|gameonlineplayersegment|GET:detail,POST:page,POST:add,POST:delete,POST:synconline,POST:update
A|gameorder|GET:detail,POST:page,POST:summary,POST:add,POST:delete,POST:send,POST:update
A|gameorderfulfillment|GET:detail,POST:export,POST:page,POST:add,POST:compensate,POST:delete,POST:refund,POST:resend,POST:update
A|gamepaymentconfig|GET:channels,GET:detail,POST:page,GET:schema,POST:add,POST:delete,POST:update
A|gamepenalty|GET:detail,POST:page,POST:add,POST:delete,POST:revoke,POST:synconlineruntime,POST:update
A|gamepenaltyappeal|GET:detail,POST:page,POST:add,POST:delete,POST:review,POST:update
A|gameredeemcode|GET:detail,POST:page,POST:add,POST:delete,POST:update
A|gameredeemcodechannel|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gameredeemcodeuserecord|GET:detail,GET:gameareaentityareaiddropdown,POST:page,POST:add,POST:delete,POST:update
A|gamereport|GET:detail,POST:page,POST:add,POST:delete,POST:linkpenalty,POST:update
A|gamerewardtemplate|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:copysnapshot,POST:delete,POST:update
A|gamerewardtemplategroup|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gamerole|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:sync,POST:update,POST:updatetosandbox,POST:updatetounsandbox
A|gametimejob|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gameuser|GET:detail,POST:page,POST:select,POST:selectstring
A|gamewebshop|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:update
A|gamewebshoporder|GET:detail,POST:page,POST:select,POST:selectstring,POST:add,POST:delete,POST:redo,POST:update
A|onlineassetauditquery|POST:page
A|onlineassetgrantcommand|POST:grant,POST:revoke
A|onlineassetledgerquery|POST:page
A|onlineassettransactionquery|GET:detail
A|onlineauditsearch|POST:page
A|onlinecontrolledcommand|POST:execute
A|onlineliveopsdispatch|POST:dispatch
A|onlinematchqueuequery|POST:overview
A|onlinematchticketquery|POST:abnormalpage,POST:failurepage
A|onlinemessageauditquery|POST:page
A|onlineoverviewquery|POST:snapshot
A|onlinepenaltylinkcommand|POST:execute
A|onlineplayertimelinequery|POST:query
A|onlinereportcase|POST:page,POST:handle
A|sessionkey|GET:detail,POST:page,POST:add,POST:delete,POST:disable,POST:enable,POST:renew,POST:rotate
P|globalchanneldefinition|POST:add,POST:delete,GET:detail,POST:page,POST:select,POST:selectstring,POST:update
P|globaldictionarydata|POST:add,POST:delete,GET:detail,GET:list,POST:page,POST:setstatus,POST:update
P|globaldictionarytype|POST:add,POST:delete,GET:detail,GET:list,POST:page,POST:setstatus,POST:update
P|globallanguage|POST:select,POST:selectstring
P|globalmenu|POST:add,POST:delete,GET:endpointpermissionmapasync,POST:update
P|globalplatform|POST:select,POST:selectstring
P|objectstorageconfig|POST:add,POST:delete,GET:detail,POST:page,GET:providers,GET:schema,GET:testconnection,POST:update
P|platformcaptchaconfig|POST:detail,POST:update
P|platformjwtconfig|POST:detail,POST:update
P|platformloggingconfig|POST:detail,POST:update
P|platformpasswordpolicyconfig|POST:detail,POST:update
P|platformratelimitconfig|POST:detail,POST:update
P|role|POST:add,POST:delete,POST:grantmenu,GET:list,GET:ownmenulist,POST:page,POST:setstatus,POST:update
P|systemconfig|POST:add,POST:batchdelete,POST:delete,GET:detail,GET:grouplist,GET:list,POST:page,POST:update
P|systemdatabase|POST:addcolumn,POST:addtable,POST:deletecolumn,POST:deletetable,GET:list,POST:updatecolumn,POST:updatetable,GET:dbtypelist/{configid},GET:tablelist/{configid}
P|systememailprovider|POST:add,POST:delete,GET:detail,POST:page,POST:sendtest,POST:update
P|systemjob|POST:cancelsleep,GET:jobclusterlist,POST:persistall
P|systemmessage|POST:sendalluser,POST:sendemail,POST:sendotheruser,POST:senduser,POST:sendusers
P|systemopenaccess|POST:add,POST:createsecret,POST:delete,POST:page,POST:update
P|user|POST:add,POST:delete,POST:grantrole,POST:page,POST:resetpwd,POST:setstatus,POST:update,GET:ownrolelist/{userid}
R|file|POST:uploadavatar,POST:uploadsignature,POST:delete,POST:downloadfile,POST:page,POST:update,POST:uploadfile,POST:uploadfilefrombase64,POST:uploadfiles
R|gameuser|POST:add,POST:addbymail,POST:ban,POST:delete,POST:unseal,POST:update
R|globaldictionarydata|GET:datalist,GET:datalist/{code}
R|globaldictionarytype|GET:alldictionarylist,GET:datalist
R|globalmenu|GET:list,GET:loginmenutree,GET:ownbuttonpermlist,GET:ownmenuidlist
R|logdiff|POST:clear,POST:page
R|logexception|POST:clear,POST:export,POST:page
R|logoperation|POST:clear,POST:export,POST:page
R|logvisit|POST:clear,POST:page
R|swagger|POST:checkurl,POST:submiturl
R|systemauth|GET:captcha,POST:login,GET:loginconfig,POST:setupsuperadminpassword,POST:logout,GET:refreshtoken,GET:userinfo,GET:watermarkconfig
R|systemcache|POST:delete,POST:deletebyprekey,GET:keylist,GET:keysbyprefixkey/{prefixkey},GET:value/{key}
R|systemconst|GET:list,GET:data/{typename}
R|systemdatabase|GET:columnlist
R|systemenum|GET:enumdatalist,GET:enumdatalistbyfield,GET:enumtypelist
R|systemjob|POST:addjobdetail,POST:addjobtrigger,POST:deletejobdetail,POST:deletejobtrigger,GET:jobtriggerlist,POST:pagejobdetail,POST:pausealljob,POST:pausejob,POST:pausetrigger,POST:runjob,POST:startalljob,POST:startjob,POST:starttrigger,POST:updatejobdetail,POST:updatejobtrigger
R|user|GET:baseinfo,POST:baseinfo,POST:changepwd
";
}
