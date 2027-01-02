<?php
require $argv[3];
$expected='a57c56a1c9ceb05ab5fef133438640fc94488c1105021f7874399f2b892fa795';
foreach([$argv[1].'/InteractsWithIO.php',__DIR__.'/reference-framework/vendor/laravel/framework/src/Illuminate/Console/Concerns/InteractsWithIO.php'] as $file) if(hash_file('sha256',$file)!==$expected) throw new RuntimeException('Pinned IO source changed.');
$specs=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR);
foreach(['console-command','console-output'] as $suite) foreach($specs[$suite]['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned message runtime changed: '.$file);
class MessageVerbosityProbe extends Illuminate\Console\Command {
    public function configureLevel($level) { $this->setVerbosity($level); }
    public function parseLevel($level=null) { return $this->parseVerbosity($level); }
}
$cases=[];
foreach([8,16,32,64,128,256] as $writerLevel) foreach([8,16,32,64,128,256,'v','vv','vvv','quiet','normal','invalid',null] as $initial) foreach([null,'','v','vv','vvv','quiet','normal','debug','V',' verbose ','0','64',16,32,64,256] as $level) {
    $buffer=new Symfony\Component\Console\Output\BufferedOutput($writerLevel);
    $output=new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer);
    $command=new MessageVerbosityProbe(); $command->setOutput($output); $command->configureLevel($initial);
    $before=$command->parseLevel(); $parsed=$command->parseLevel($level);
    $command->info('info',$level); $command->comment('comment',$level); $command->question('question',$level); $command->error('error',$level); $command->warn('warn',$level); $command->alert('alert',$level);
    $command->configureLevel($level); $after=$command->parseLevel();
    $command->line('default'); $command->line('styled','info');
    $cases[]=compact('writerLevel','initial','level','before','parsed','after')+['output'=>$buffer->fetch(),'newline'=>PHP_EOL,'writerAfter'=>$output->getVerbosity()];
}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned Laravel command message threshold parsing and mutation, independently of output verbosity.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
