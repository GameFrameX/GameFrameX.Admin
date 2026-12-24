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
raise unless stages.map { |stage| stage['imports'] } == [nil, source, nil, source]
raise unless stages.drop(1).map { |stage| stage['script'] } == %w[validate build release].map { |action| "bash build/production.sh #{action}" }
puts 'PASS 代码 → main → 部署正式环境 → web_trigger_admin_production，仅 Owner，无参数'

require 'json'
require 'open3'

# 使用真实 YAML 解析器和只含虚构值的封闭环境。模拟请求体仅在内存中比对。
services = %w[WEB CLIENT HUB WEB_VUE]
objects = {}
services.each_with_index do |service, index|
  prefix = "PRODUCTION_#{service}_"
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
document = objects.map do |key, value|
  "#{key}: |-\n" + JSON.pretty_generate(value).lines.map { |line| '  ' + line }.join
end.join("\n")
blocks = YAML.safe_load(document)
compact = objects.transform_values { |value| JSON.generate(value) }
raise unless blocks.size == 12 && blocks.values.all? { |value| value.include?("\n") }

setup = File.read('build/test-production.sh').split('# 仅从标准输入读取', 2).first
def run_configuration(setup, parameters, action, failure = nil)
  environment = {'PATH' => ENV.fetch('PATH')}
  parameters.each { |key, value| environment['CASE_' + key] = value }
  script = setup + <<~'BASH'
    for key in ${!CASE_PRODUCTION_@}; do
      export "${key#CASE_}=${!key}"
    done
    curl() { jq -c . >&3; echo 200; }
    run_case "$1" 2>&1
  BASH
  output, status = Open3.capture2e(environment, 'bash', '-c', script, 'offline', action, unsetenv_others: true)
  bodies, messages = output.lines.partition { |line| line.start_with?('{') }
  logs = messages.join
  raise '日志包含虚构参数值' if logs.include?('private-marker') || logs.include?('.invalid')
  if failure
    raise "未安全拒绝 #{failure}" unless status.exitstatus == 1 && bodies.empty? && !logs.include?('mock-push') && logs.include?(failure)
  else
    raise "异常退出 #{action}" unless status.success?
  end
  bodies.map { |body| JSON.parse(body) }
end

[compact, blocks, blocks.transform_values { |value| value.gsub("\n", "\r\n") + "\r\n" }].map do |parameters|
  run_configuration(setup, parameters, 'validate')
  requests = run_configuration(setup, parameters, 'release')
  raise unless requests.size == 4
  services.zip(requests).each do |service, request|
    %w[PORTS VOLUMES ENVIRONMENTS].each do |field|
      raise unless request[field.downcase] == objects.fetch("PRODUCTION_#{service}_#{field}")
    end
  end
  requests
end.uniq.size == 1 or raise '请求体不等价'

invalid = blocks.keys.map { |key| [{key => "{\n\"private-marker\": true\n}"}, key] }
['[]', 'null', '{}{}', '{"x":"private-marker"', '{"1":"2","1":"3"}', '{"1":2}', '{"0":"2"}',
 '{"65536":"2"}', '{"1":"65536"}', '{"1":"2\n"}', '{"1":"2","3":{}}'].each do |value|
  invalid << [{'PRODUCTION_WEB_PORTS' => value}, 'PRODUCTION_WEB_PORTS']
end
invalid << [{'PRODUCTION_HUB_PORTS' => compact.fetch('PRODUCTION_WEB_PORTS')}, '宿主机端口冲突']
invalid << [{'PRODUCTION_API_KEY' => "private-marker\nsecond"}, 'PRODUCTION_API_KEY']
%w[WEB CLIENT HUB].each do |service|
  key = "PRODUCTION_#{service}_ENVIRONMENTS"
  invalid << [{key => JSON.generate(objects[key].reject { |name, _| name == 'GAMEFRAMEX_SECRET_ENCRYPTION_KEY' })}, key]
end
invalid << [{'PRODUCTION_HUB_ENVIRONMENTS' => compact['PRODUCTION_HUB_ENVIRONMENTS'].sub('"GAMEFRAMEX_SECRET_ENCRYPTION_KEY":"fixture"', '"GAMEFRAMEX_SECRET_ENCRYPTION_KEY":"different"')}, '三端不一致']
invalid.each do |changes, reason|
  %w[validate release].each { |action| run_configuration(setup, blocks.merge(changes), action, reason) }
end
puts "PASS YAML |-、单行、CRLF 四请求等价，12 项转义与空格保真，#{invalid.size * 2} 项非法输入及脱敏检查"
