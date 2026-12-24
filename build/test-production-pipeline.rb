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
