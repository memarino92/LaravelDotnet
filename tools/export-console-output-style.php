<?php
require $argv[3];
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-output-style'];
foreach ($spec['runtimeFiles'] as $file=>$hash) if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned output source changed: '.$file);
if (hash_file('sha256',$argv[1].'/OutputStyleTest.php')!==$spec['files']['tests/Console/OutputStyleTest.php']) throw new RuntimeException('Original output tests changed.');
$cases=[];
foreach ([8,16,32,64,128,256] as $verbosity) foreach ([false,true] as $nested) foreach (['write','writeln','newLine','iterable-write','iterable-writeln','underlying'] as $operation) foreach (["",'Foo',"Foo\n","Foo\r\n\n"] as $message) foreach ([16,32,64,256] as $minimum) {
    $buffer=new Symfony\Component\Console\Output\BufferedOutput($verbosity);
    $inner=new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer);
    $style=$nested ? new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$inner) : $inner;
    $states=[];
    $capture=function() use ($style,&$states) { $states[]=['count'=>$style->newLinesWritten(),'written'=>$style->newLineWritten(),'quiet'=>$style->isQuiet(),'verbose'=>$style->isVerbose(),'veryVerbose'=>$style->isVeryVerbose(),'debug'=>$style->isDebug()]; };
    $capture();
    match($operation) {
        'write'=>$style->write($message,false,$minimum),
        'writeln'=>$style->writeln($message,$minimum),
        'newLine'=>$style->newLine(2),
        'iterable-write'=>$style->write(['A',$message],true,$minimum),
        'iterable-writeln'=>$style->writeln(['A',$message],$minimum),
        'underlying'=>$inner->writeln($message,$minimum),
    };
    $capture(); $style->setVerbosity(64); $style->writeln('tail',64); $capture();
    $cases[]=compact('verbosity','nested','operation','message','minimum','states')+['newline'=>PHP_EOL,'output'=>$buffer->fetch()];
}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned Laravel OutputStyle; six verbosity thresholds, nested writers and original newline operations.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
