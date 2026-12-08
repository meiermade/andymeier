import { staging } from '../config'
import './record'

if (!staging) {
    require('./redirect')
    require('./settings')
    require('./waf')
}
