<?php
require $argv[3];
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-output'];
foreach ($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned output source changed: '.$file);
if(hash_file('sha256',$argv[1].'/OutputTest.php')!==$spec['files']['Tests/Output/OutputTest.php']) throw new RuntimeException('Original output tests changed.');
$cases=[];
foreach([8,16,32,64,128,256] as $verbosity) foreach([false,true] as $decorated) foreach([false,true] as $nested) foreach([0,1,2,4,3,7,8,16,17,18,20,32,33,34,36,64,65,66,68,128,256,512] as $options) foreach(['write','writeln','iterable-write','iterable-writeln'] as $operation) foreach(['','text',"<info>green</info>\n",'<unknown>literal</unknown>','<fg=red;options=bold>x</>','\\<info\\>escaped','<info>open','<info>first<comment>nested</comment>last</info>'] as $message) {
    $formatter=new Symfony\Component\Console\Formatter\OutputFormatter($decorated);
    $buffer=new Symfony\Component\Console\Output\BufferedOutput($verbosity,$decorated,$formatter);
    $inner=new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer);
    $style=$nested?new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$inner):$inner;
    match($operation) {
        'write'=>$style->write($message,false,$options), 'writeln'=>$style->writeln($message,$options),
        'iterable-write'=>$style->write(['start',$message],true,$options), 'iterable-writeln'=>$style->writeln(['start',$message],$options),
    };
    $cases[]=compact('verbosity','decorated','nested','options','operation','message')+['newline'=>PHP_EOL,'output'=>$buffer->fetch(),'count'=>$style->newLinesWritten(),'written'=>$style->newLineWritten()];
}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned unchanged Symfony OutputTest and Laravel OutputStyle; normal/raw/plain option masks, verbosity and nested formatting.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
