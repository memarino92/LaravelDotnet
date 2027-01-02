<?php
require $argv[3];
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
$expected=$manifest['fixtures']['console-message-helpers']['files']['src/Illuminate/Console/Concerns/InteractsWithIO.php'];
foreach([$argv[1].'/InteractsWithIO.php',__DIR__.'/reference-framework/vendor/laravel/framework/src/Illuminate/Console/Concerns/InteractsWithIO.php'] as $file) if(hash_file('sha256',$file)!==$expected) throw new RuntimeException('Pinned IO source changed.');
$specs=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR);
foreach(['console-command','console-output'] as $suite) foreach($specs[$suite]['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned helper runtime changed: '.$file);
$cases=[];
foreach([8,16,32,64,128,256] as $verbosity) foreach([false,true] as $decorated) foreach(['line','info','comment','question','error','warn','alert'] as $method) foreach(['','hello','日本語','é','😀','<info>green</info>','<b>html</b>',"first\nsecond",'\\<info\\>','a\0b'] as $message) foreach([16,32,64,256] as $minimum) {
    foreach($method==='warn'?[false,true]:[false] as $customWarning) {
        $formatter=new Symfony\Component\Console\Formatter\OutputFormatter($decorated);
        if($customWarning) $formatter->setStyle('warning',new Symfony\Component\Console\Formatter\OutputFormatterStyle('green',null,['bold']));
        $buffer=new Symfony\Component\Console\Output\BufferedOutput($verbosity,$decorated,$formatter);
        $output=new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer);
        $command=new Illuminate\Console\Command(); $command->setOutput($output);
        if($method==='line') $command->line($message,null,$minimum); else $command->$method($message,$minimum);
        $cases[]=compact('verbosity','decorated','method','message','minimum','customWarning')+['newline'=>PHP_EOL,'output'=>$buffer->fetch(),'warning'=>$formatter->hasStyle('warning'),'count'=>$output->newLinesWritten(),'written'=>$output->newLineWritten()];
    }
}
file_put_contents($argv[2],json_encode(['reference'=>'Real message helper calls against pinned Laravel InteractsWithIO and formatter runtime.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
