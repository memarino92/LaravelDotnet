<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['console-debug-formatter'];
if(hash_file('sha256',$argv[1].'/ProcessHelperTest.php')!==$spec['files']['Tests/Helper/ProcessHelperTest.php']) throw new RuntimeException('Original process helper tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned debug formatter runtime changed: '.$path);
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('TERMINAL_EMULATOR');putenv('KONSOLE_VERSION');putenv('IDEA_INITIAL_DIRECTORY');
$cases=[];
$emit=static function(array $steps) use(&$cases):void {
    $helper=new Symfony\Component\Console\Helper\DebugFormatterHelper();$frames=[];
    foreach($steps as $step) {$operation=$step[0];$arguments=array_slice($step,1);$markup=$helper->{$operation}(...$arguments);$frames[]=['step'=>$step,'markup'=>$markup,'plain'=>(new Symfony\Component\Console\Formatter\OutputFormatter(false))->format($markup),'decorated'=>(new Symfony\Component\Console\Formatter\OutputFormatter(true))->format($markup)];}
    $cases[]=['frames'=>$frames];
};
foreach(['','42',"first\nsecond\n",'<info>42</info>',"tail\\","日本語 👩‍💻", "first\r\nsecond"] as $buffer) foreach([false,true] as $successful) foreach([['RUN','OUT','ERR','RES'],['','','',''],['BEGIN','STDOUT','STDERR','END']] as [$start,$out,$err,$stop]) {
    $emit([['start','a','command',$start],['progress','a',$buffer,false,$out,$err],['progress','a','continued',false,$out,$err],['progress','a',$buffer,true,$out,$err],['progress','a','continued error',true,$out,$err],['progress','a','back',false,$out,$err],['stop','a','result',$successful,$stop],['progress','a','after stop',false,$out,$err],['stop','a','again',$successful,$stop],['start','a','restart',$start],['stop','a','restarted',$successful,$stop]]);
}
$steps=[];for($i=0;$i<20;$i++)$steps[]=['start',(string)$i,'command '.$i];for($i=19;$i>=0;$i--){$steps[]=['progress',(string)$i,"first\nlast",(bool)($i%2)];$steps[]=['stop',(string)$i,'done',(bool)($i%2)];}$emit($steps);
$emit([['start','a','first'],['start','b','second'],['progress','a','one'],['progress','b','two',true],['progress','a','three',true],['stop','b','failed',false],['stop','a','done',true]]);
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
