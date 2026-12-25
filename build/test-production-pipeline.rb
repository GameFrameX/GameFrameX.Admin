# encoding: UTF-8
require 'yaml'
buttons = YAML.load_file('.cnb/web_trigger.yml')
pipeline = YAML.load_file('.cnb.yml')
event = 'web_trigger_admin_production'
raise unless buttons.keys == ['branch'] && buttons['branch'].length == 1
branch = buttons['branch'].first
raise unless branch.keys.sort == %w[buttons reg] && branch['reg'] == '^main$' && branch['buttons'].length == 1
button = branch['buttons'].first
raise unless button.keys.sort == %w[description event name permissions]
raise unless button['name'] == '部署正式环境' && button['permissions'] == {'roles' => ['owner']}
raise unless button['event'] == event && pipeline.keys == ['main'] && pipeline['main'].keys == [event]
jobs = pipeline['main'][event]
raise unless jobs.length == 1
stages = jobs.first.fetch('stages')
release = stages.last
raise unless release.fetch('lock') == {'key' => 'admin-production-release', 'expires' => 3600, 'wait' => false}
raise unless release.fetch('timeout') == '1800s'
# 离线按 CNB 锁语义模拟不同提交竞争同一发布任务，不能证明平台实际调度。
locks = {release.fetch('lock').fetch('key') => Mutex.new}
lock = locks.fetch('admin-production-release')
lock.synchronize do
  contender = Thread.new { locks.fetch(release.fetch('lock').fetch('key')).try_lock }
  raise if contender.value
end
raise unless lock.try_lock
lock.unlock
puts 'PASS 发布任务锁配置及离线竞争模拟，锁释放后可重新获取'
source = 'https://cnb.cool/GameFrameX/GameFrameX.Admin.Production.Secrets/-/blob/main/production.yml'
raise unless stages.map { |stage| stage['imports'] } == [nil, source, source, source]
raise unless stages.drop(1).map { |stage| stage['script'] } == %w[validate build release].map { |action| "bash build/production.sh #{action}" }
puts 'PASS 代码 → main → 部署正式环境 → web_trigger_admin_production，仅 Owner，无参数'

require 'json'
require 'open3'

# 使用真实 YAML 解析器和只含虚构值的封闭环境。模拟请求体仅在内存中比对。
services = %w[WEB CLIENT HUB WEB_VUE]
objects = {}
services.each_with_index do |service, index|
  prefix = "DEPLOY_#{service}_"
  objects[prefix + 'PORTS'] = {(18080 + index).to_s => '8080'}
  objects[prefix + 'VOLUMES'] = {"/fixture/space #{index}" => '/container/data'}
  settings = if service == 'WEB_VUE'
               {'VITE_API_URL' => 'https://production.invalid'}
             else
               {'DBTYPE' => 'PostgreSQL', 'CONNECTIONSTRING' => 'fixture', 'GAMEFRAMEX_SECRET_ENCRYPTION_KEY' => 'fixture'}
             end
  settings['MARKER'] = "  private-marker  \"引号\" \\path\n换行\t空格  "
  objects[prefix + 'ENVIRONMENTS'] = settings
end
scalars = {
  'DEPLOY_OPERATOR_ID' => '123',
  'DEPLOY_AUTH_REGISTRY' => 'alternate.example:5001',
  'DEPLOY_API_URL' => 'https://production.invalid/createAndStart',
  'DEPLOY_API_KEY' => 'private-marker._~+/==',
  'DEPLOY_AUTH_USERNAME' => 'reader+fixture',
  'DEPLOY_AUTH_PASSWORD' => 'private-marker:%$#\\ "引号"  ',
  'DEPLOY_NETWORK_NAME' => 'Fixture.NET_1'
}
services.each { |service| scalars["DEPLOY_#{service}_CONTAINER_NAME"] = "Fixture.#{service}" }
authentication = %w[DEPLOY_AUTH_USERNAME DEPLOY_AUTH_PASSWORD]
def block_document(parameters)
  parameters.map do |key, value|
    "#{key}: |-\n" + value.lines.map { |line| '  ' + line }.join
  end.join("\n") + "\n"
end
single_lines = scalars.merge(objects.transform_values { |value| JSON.generate(value) })
compact = YAML.safe_load(single_lines.map { |key, value| "#{key}: #{JSON.generate(value)}" }.join("\n"))
raise unless compact == single_lines
document = block_document(scalars.merge(objects.transform_values { |value| JSON.pretty_generate(value) }))
blocks = YAML.safe_load(document)
windows = YAML.safe_load(document.gsub("\n", "\r\n"))
raise unless blocks.size == 23 && blocks == windows && blocks.slice(*scalars.keys) == scalars
raise unless objects.keys.all? { |key| blocks.fetch(key).include?("\n") }

setup = File.read('build/test-production.sh').split('# 离线用例开始', 2).first
def run_configuration(setup, parameters, action, failure = nil)
  environment = {'PATH' => ENV.fetch('PATH')}
  parameters.each { |key, value| environment['CASE_' + key] = value }
  script = setup + <<~'BASH'
    for key in ${!CASE_DEPLOY_@}; do
      export "${key#CASE_}=${!key}"
    done
    curl() {
      while [[ $# -gt 0 && $1 != --config ]]; do shift; done
      [[ $# -ge 2 ]] || exit 91
      local configuration
      configuration=$(cat "$2")
      [[ $configuration == "url = \"$CASE_DEPLOY_API_URL\""$'\n'"header = \"Authorization: Bearer $CASE_DEPLOY_API_KEY\"" ]] || exit 92
      jq -c . >&3
      printf '\n200 0.125'
    }
    run_case "$1" 2>&1
  BASH
  output, status = Open3.capture2e(environment, 'bash', '-c', script, 'offline', action, unsetenv_others: true)
  bodies, messages = output.lines.partition { |line| line.start_with?('{') }
  logs = messages.join
  raise '日志包含虚构参数值' if logs.match?(/203\.0\.113\.|xn--|XN--|private-marker|\.invalid|reader\+fixture|Fixture\./)
  if failure
    raise "未安全拒绝 #{failure}" unless status.exitstatus == 1 && bodies.empty? && !logs.include?('mock-push') && logs.include?(failure)
  else
    raise "异常退出 #{action}" unless status.success?
  end
  bodies.map { |body| JSON.parse(body) }
end

def verify_requests(setup, parameters, services, objects)
  run_configuration(setup, parameters, 'validate')
  requests = run_configuration(setup, parameters, 'release')
  raise unless requests.size == 4
  services.zip(requests).each do |service, request|
    image = service == 'WEB_VUE' ? 'web-vue' : service.downcase + '-api'
    raise unless request['ImageName'] == "#{parameters.fetch('DEPLOY_AUTH_REGISTRY')}/gameframex/gameframex.admin/production/#{image}"
    raise unless request['Tag'] == 'a' * 40 && request['IsRecreate'] == true
    raise unless request['ContainerName'] == parameters.fetch("DEPLOY_#{service}_CONTAINER_NAME")
    raise unless request['NetworkConfig'] == {'Name' => parameters.fetch('DEPLOY_NETWORK_NAME')}
    raise unless request['Auth'] == {'Username' => parameters.fetch('DEPLOY_AUTH_USERNAME'),
                                     'Password' => parameters.fetch('DEPLOY_AUTH_PASSWORD'), 'Registry' => parameters.fetch('DEPLOY_AUTH_REGISTRY')}
    %w[PORTS VOLUMES ENVIRONMENTS].each do |field|
      raise unless request[field.downcase] == objects.fetch("DEPLOY_#{service}_#{field}")
    end
  end
  requests
end
raw_windows = blocks.merge(blocks.slice(*objects.keys).transform_values { |value| value.gsub("\n", "\r\n") + "\r\n" })
results = [compact, blocks, windows, raw_windows].map { |parameters| verify_requests(setup, parameters, services, objects) }
raise '请求体不等价' unless results.uniq.size == 1

# YAML 物理行结束符会规范化；额外注入真实 CRLF，验证已导入字符串本身不被改写。
multiline = blocks.merge(authentication.to_h { |field| [field, "private-marker  #$%\\\n  第二行 \"text\"  "] })
parsed = YAML.safe_load(block_document(multiline))
raise unless parsed == multiline
verify_requests(setup, parsed, services, objects)
verify_requests(setup, parsed.merge(parsed.slice(*authentication).transform_values { |value| value.gsub("\n", "\r\n") }), services, objects)

alternate = objects.transform_values do |mapping|
  mapping.key?('DBTYPE') ? mapping.merge('DBTYPE' => 'MySql', 'CONNECTIONSTRING' => 'Server=database.invalid', 'GAMEFRAMEX_SECRET_ENCRYPTION_KEY' => 'alternate') : mapping
end
verify_requests(setup, blocks.merge(alternate.transform_values { |mapping| JSON.generate(mapping) }), services, alternate)
invalid = objects.keys.map { |key| [{key => "{\n\"private-marker\": true\n}"}, key] }
['[]', 'null', '{}{}', '{"x":"private-marker"', '{"1":"2","1":"3"}', '{"1":2}', '{"0":"2"}',
 '{"65536":"2"}', '{"1":"65536"}', '{"1":"2\n"}', '{"1":"2","3":{}}'].each do |value|
  invalid << [{'DEPLOY_WEB_PORTS' => value}, 'DEPLOY_WEB_PORTS']
end
invalid << [{'DEPLOY_HUB_PORTS' => compact.fetch('DEPLOY_WEB_PORTS')}, '宿主机端口冲突']
invalid << [{'DEPLOY_API_KEY' => "private-marker\nsecond"}, 'DEPLOY_API_KEY']
%w[WEB CLIENT HUB].each do |service|
  key = "DEPLOY_#{service}_ENVIRONMENTS"
  %w[DBTYPE CONNECTIONSTRING GAMEFRAMEX_SECRET_ENCRYPTION_KEY].each do |field|
    invalid << [{key => JSON.generate(objects[key].reject { |name, _| name == field })}, key]
    invalid << [{key => JSON.generate(objects[key].merge(field => '  '))}, key]
  end
  invalid << [{key => JSON.generate(objects[key].merge('DBTYPE' => 'bad/type'))}, key]
end
invalid << [{'DEPLOY_HUB_ENVIRONMENTS' => compact['DEPLOY_HUB_ENVIRONMENTS'].sub('"GAMEFRAMEX_SECRET_ENCRYPTION_KEY":"fixture"', '"GAMEFRAMEX_SECRET_ENCRYPTION_KEY":"different"')}, '三端不一致']
(scalars.keys - authentication).each do |field|
  parsed = YAML.safe_load(block_document(field => "#{scalars[field]}\nprivate-marker"))
  invalid << [parsed, field]
  invalid << [{field => "#{scalars[field]}\r\nprivate-marker"}, field]
end
authentication.each { |field| invalid << [{field => " \n\t "}, field] }
invalid << [{'DEPLOY_API_KEY' => 'private-marker second'}, 'DEPLOY_API_KEY']
invalid.each do |changes, reason|
  %w[validate release].each { |action| run_configuration(setup, blocks.merge(changes), action, reason) }
end
puts "PASS 23 项 YAML |-、单行、CRLF 四请求等价，认证多行、转义与空格保真，#{invalid.size * 2} 项非法输入及脱敏检查"

# 前端直接使用配置值。模拟 curl 已独立核对部署接口和 Bearer 头。
raise unless stages.first.fetch('script').split.include?('nodejs')
frontend = 'DEPLOY_WEB_VUE_ENVIRONMENTS'
addresses = [
  'https://xn--bcher-kva.invalid/', 'https://API.XN--FIQS8S.invalid:8443/Mixed?q=1',
  'https://api-two.invalid', 'https://API-Three.invalid:8443/V1/%E6%B5%8B%E8%AF%95/?client=A+B&v=2',
  'http://api.invalid', 'http://192.0.2.2:8080/api', 'https://192.0.2.1:443/', 'https://[2001:db8::1]/api/'
]
addresses.each do |address|
  expected = objects.merge(frontend => objects.fetch(frontend).merge('VITE_API_URL' => address))
  parameters = blocks.merge(frontend => JSON.pretty_generate(expected.fetch(frontend)))
  verify_requests(setup, parameters, services, expected)
end
invalid_addresses = [
  'https://xn--a.invalid/', 'https://xn--abc.invalid/', 'https://sub.XN--0.invalid/',
  'https://xn--bcher-kva.xn--a.invalid/', 'https://127.1/', 'https://0x7f000001/',
  nil, '', ' ', 'ftp://private-marker.invalid', 'https://', 'https:///missing', '//private-marker.invalid',
  'https://private-marker.invalid:0', 'https://private-marker.invalid:65536', 'https://invalid:abc',
  'https://private-marker.invalid:', 'https://private-marker@api.invalid', 'https://-bad.invalid',
  'https://bad..invalid', 'https://999.0.0.1', 'https://[bad]', 'https://[::1]bad',
  'https://private-marker.invalid/%0A', 'https://private-marker.invalid/%GG',
  "https://private-marker.invalid/\r\nsecond", "https://private-marker.invalid/\t",
  "https://private-marker.invalid/\u0000", "https://private-marker.invalid/\u007f",
  'https://private-marker.invalid/ bad', 'https://private-marker.invalid/"', 'https://private-marker.invalid/\bad'
]
invalid_addresses.each do |address|
  settings = address.nil? ? {} : {'VITE_API_URL' => address}
  parameters = blocks.merge(frontend => JSON.generate(settings))
  %w[validate release].each { |action| run_configuration(setup, parameters, action, 'VITE_API_URL') }
end
puts "PASS 前端 HTTP(S) 原文传递 #{addresses.size} 组，非法输入 #{invalid_addresses.size * 2} 次零推送零请求"
